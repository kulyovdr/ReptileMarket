from django.contrib.auth import get_user_model
from django.contrib.auth.password_validation import validate_password
from rest_framework import serializers


User = get_user_model()


class UserSerializer(serializers.ModelSerializer):
    photo = serializers.ImageField(required=False, allow_null=True)

    class Meta:
        model = User
        fields = ("id", "username", "email", "first_name", "last_name", "city", "bio", "photo", "date_joined")
        read_only_fields = ("id", "date_joined")

    def validate_photo(self, value):
        if value and value.size > 5 * 1024 * 1024:
            raise serializers.ValidationError("Размер фото не должен превышать 5 МБ.")
        return value

    def update(self, instance, validated_data):
        old_photo = instance.photo
        clear_photo = validated_data.get("photo", "not-provided") is None
        if clear_photo:
            validated_data["photo"] = ""
        instance = super().update(instance, validated_data)
        if old_photo and (clear_photo or old_photo.name != instance.photo.name):
            old_photo.delete(save=False)
        return instance

class RegisterSerializer(serializers.ModelSerializer):
    password = serializers.CharField(write_only=True, validators=[validate_password])

    class Meta:
        model = User
        fields = ("id", "username", "email", "password", "first_name", "last_name", "city")
        read_only_fields = ("id",)

    def create(self, validated_data):
        return User.objects.create_user(**validated_data)
