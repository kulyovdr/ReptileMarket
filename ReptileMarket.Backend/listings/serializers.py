from datetime import date

from rest_framework import serializers

from accounts.serializers import UserSerializer
from .models import Favorite, Listing, ListingImage


class ListingImageSerializer(serializers.ModelSerializer):
    class Meta:
        model = ListingImage
        fields = ("id", "image", "position")


class ListingSerializer(serializers.ModelSerializer):
    seller = UserSerializer(read_only=True)
    images = ListingImageSerializer(many=True, read_only=True)
    is_favorite = serializers.SerializerMethodField()
    age = serializers.SerializerMethodField()

    class Meta:
        model = Listing
        fields = (
            "id", "seller", "species", "morph", "price", "city", "address", "sex",
            "hatch_date", "hatch_date_approx", "age", "diet", "breeding", "shipping",
            "exchange", "weight_grams", "description", "status", "images", "is_favorite",
            "created_at", "updated_at",
        )
        read_only_fields = ("id", "seller", "created_at", "updated_at")

    def get_is_favorite(self, listing):
        user = self.context["request"].user
        return user.is_authenticated and listing.favorited_by.filter(user=user).exists()

    def get_age(self, listing):
        if not listing.hatch_date:
            return None
        return max(0, (date.today() - listing.hatch_date).days // 30)


class FavoriteSerializer(serializers.ModelSerializer):
    listing = ListingSerializer(read_only=True)

    class Meta:
        model = Favorite
        fields = ("id", "listing", "created_at")
