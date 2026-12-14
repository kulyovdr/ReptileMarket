from django.db.models import Q
from django.shortcuts import get_object_or_404
from django.utils import timezone
from rest_framework import permissions, status, viewsets
from rest_framework.decorators import action
from rest_framework.exceptions import ValidationError
from rest_framework.response import Response

from listings.models import Listing
from .models import Chat, Message
from .serializers import ChatSerializer, CreateChatSerializer, CreateMessageSerializer, MessageSerializer


class ChatViewSet(viewsets.GenericViewSet):
    permission_classes = [permissions.IsAuthenticated]
    serializer_class = ChatSerializer

    def get_queryset(self):
        return Chat.objects.filter(Q(buyer=self.request.user) | Q(seller=self.request.user)).select_related(
            "buyer", "seller", "listing", "listing__seller"
        ).prefetch_related("messages")

    def list(self, request):
        chats = self.get_queryset()
        return Response(ChatSerializer(chats, many=True, context={"request": request}).data)

    def retrieve(self, request, pk=None):
        chat = get_object_or_404(self.get_queryset(), pk=pk)
        chat.messages.exclude(sender=request.user).filter(read_at__isnull=True).update(read_at=timezone.now())
        messages = MessageSerializer(chat.messages.select_related("sender"), many=True, context={"request": request}).data
        return Response({"chat": ChatSerializer(chat, context={"request": request}).data, "messages": messages})

    def create(self, request):
        serializer = CreateChatSerializer(data=request.data)
        serializer.is_valid(raise_exception=True)
        listing = get_object_or_404(Listing, pk=serializer.validated_data["listing_id"], status=Listing.Status.ACTIVE)
        if listing.seller_id == request.user.id:
            raise ValidationError({"listing_id": "Нельзя начать чат с самим собой по своему объявлению."})
        chat, created = Chat.objects.get_or_create(listing=listing, buyer=request.user, seller=listing.seller)
        return Response(ChatSerializer(chat, context={"request": request}).data, status=201 if created else 200)

    @action(detail=True, methods=["get", "post"])
    def messages(self, request, pk=None):
        chat = get_object_or_404(self.get_queryset(), pk=pk)
        if request.method == "GET":
            messages = chat.messages.select_related("sender")
            after = request.query_params.get("after")
            if after is not None:
                try:
                    messages = messages.filter(id__gt=int(after))
                except ValueError:
                    raise ValidationError({"after": "Ожидается целочисленный ID сообщения."})
            messages.filter(read_at__isnull=True).exclude(sender=request.user).update(read_at=timezone.now())
            return Response(MessageSerializer(messages, many=True, context={"request": request}).data)
        serializer = CreateMessageSerializer(data=request.data)
        serializer.is_valid(raise_exception=True)
        message = serializer.save(chat=chat, sender=request.user)
        chat.save(update_fields=("updated_at",))
        return Response(MessageSerializer(message, context={"request": request}).data, status=status.HTTP_201_CREATED)
