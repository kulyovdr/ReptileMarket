from rest_framework import serializers

from accounts.serializers import UserSerializer
from listings.serializers import ListingSerializer
from .models import Chat, Message


class MessageSerializer(serializers.ModelSerializer):
    sender = UserSerializer(read_only=True)

    class Meta:
        model = Message
        fields = ("id", "sender", "text", "created_at", "read_at")
        read_only_fields = ("id", "sender", "created_at", "read_at")


class ChatSerializer(serializers.ModelSerializer):
    buyer = UserSerializer(read_only=True)
    seller = UserSerializer(read_only=True)
    listing = ListingSerializer(read_only=True)
    last_message = serializers.SerializerMethodField()
    unread_count = serializers.SerializerMethodField()

    class Meta:
        model = Chat
        fields = ("id", "buyer", "seller", "listing", "last_message", "unread_count", "created_at", "updated_at")
        read_only_fields = fields

    def get_last_message(self, chat):
        message = chat.messages.order_by("-created_at").first()
        return MessageSerializer(message, context=self.context).data if message else None

    def get_unread_count(self, chat):
        request = self.context.get("request")
        if request is None or not request.user.is_authenticated:
            return 0
        return chat.messages.filter(read_at__isnull=True).exclude(sender=request.user).count()


class CreateChatSerializer(serializers.Serializer):
    listing_id = serializers.IntegerField()


class CreateMessageSerializer(serializers.ModelSerializer):
    class Meta:
        model = Message
        fields = ("id", "text", "created_at")
        read_only_fields = ("id", "created_at")

    def validate_text(self, value):
        value = value.strip()
        if not value:
            raise serializers.ValidationError("Сообщение не может быть пустым.")
        return value
