from django.db.models import Prefetch
from rest_framework import permissions, status, viewsets
from rest_framework.decorators import action
from rest_framework.exceptions import ValidationError
from rest_framework.parsers import FormParser, JSONParser, MultiPartParser
from rest_framework.response import Response

from .filters import ListingFilter
from .models import Favorite, Listing, ListingImage
from .permissions import IsSellerOrReadOnly
from .serializers import FavoriteSerializer, ListingImageSerializer, ListingSerializer


class ListingViewSet(viewsets.ModelViewSet):
    serializer_class = ListingSerializer
    permission_classes = [IsSellerOrReadOnly]
    filterset_class = ListingFilter
    search_fields = ("species", "morph", "description", "city")
    ordering_fields = ("created_at", "price", "hatch_date")
    parser_classes = [JSONParser, MultiPartParser, FormParser]

    def get_queryset(self):
        queryset = Listing.objects.select_related("seller").prefetch_related("images")
        if self.action in ("list", "retrieve"):
            queryset = queryset.exclude(status=Listing.Status.ARCHIVED)
        if self.action == "my_listings":
            return queryset.filter(seller=self.request.user)
        return queryset

    def perform_create(self, serializer):
        if not self.request.user.is_authenticated:
            raise permissions.NotAuthenticated()
        serializer.save(seller=self.request.user)

    def perform_update(self, serializer):
        if "seller" in serializer.validated_data:
            raise ValidationError({"seller": "Нельзя менять владельца объявления."})
        serializer.save()

    @action(detail=False, methods=["get"], permission_classes=[permissions.IsAuthenticated], url_path="mine")
    def my_listings(self, request):
        page = self.paginate_queryset(self.filter_queryset(self.get_queryset()))
        serializer = self.get_serializer(page, many=True)
        return self.get_paginated_response(serializer.data)

    @action(detail=True, methods=["post", "delete"], permission_classes=[permissions.IsAuthenticated])
    def favorite(self, request, pk=None):
        listing = self.get_object()
        favorite, created = Favorite.objects.get_or_create(user=request.user, listing=listing)
        if request.method == "DELETE":
            favorite.delete()
            return Response(status=status.HTTP_204_NO_CONTENT)
        return Response({"is_favorite": True}, status=status.HTTP_201_CREATED if created else status.HTTP_200_OK)

    @action(detail=True, methods=["post"], permission_classes=[permissions.IsAuthenticated], parser_classes=[MultiPartParser, FormParser])
    def images(self, request, pk=None):
        listing = self.get_object()
        if listing.seller_id != request.user.id:
            return Response({"detail": "Редактировать фотографии может только владелец."}, status=403)
        upload = request.FILES.get("image")
        if not upload:
            raise ValidationError({"image": "Передайте файл изображения."})
        if not upload.content_type.startswith("image/"):
            raise ValidationError({"image": "Допускаются только изображения."})
        if upload.size > 10 * 1024 * 1024:
            raise ValidationError({"image": "Размер изображения не должен превышать 10 МБ."})
        if listing.images.count() >= 4:
            raise ValidationError({"image": "К объявлению можно добавить не более четырёх фотографий."})
        image = ListingImage.objects.create(listing=listing, image=upload, position=listing.images.count())
        return Response(ListingImageSerializer(image, context=self.get_serializer_context()).data, status=201)


class FavoriteViewSet(viewsets.ReadOnlyModelViewSet):
    serializer_class = FavoriteSerializer
    permission_classes = [permissions.IsAuthenticated]

    def get_queryset(self):
        return Favorite.objects.filter(user=self.request.user).select_related("listing", "listing__seller").prefetch_related("listing__images")
