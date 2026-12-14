from django.conf import settings
from django.core.validators import MinValueValidator
from django.db import models


class Listing(models.Model):
    class Sex(models.TextChoices):
        MALE = "male", "Самец"
        FEMALE = "female", "Самка"
        INCUBATION_FEMALE = "incubation-female", "Инкубация под самку"
        INCUBATION_MALE = "incubation-male", "Инкубация под самца"
        UNKNOWN = "unknown", "Неопределённо"

    class Status(models.TextChoices):
        ACTIVE = "active", "Активно"
        RESERVED = "reserved", "Зарезервировано"
        SOLD = "sold", "Продано"
        ARCHIVED = "archived", "В архиве"

    seller = models.ForeignKey(settings.AUTH_USER_MODEL, on_delete=models.CASCADE, related_name="listings")
    species = models.CharField(max_length=120, db_index=True)
    morph = models.CharField(max_length=120, blank=True, db_index=True)
    price = models.PositiveIntegerField(validators=[MinValueValidator(0)])
    city = models.CharField(max_length=100, db_index=True)
    address = models.CharField(max_length=255, blank=True)
    sex = models.CharField(max_length=24, choices=Sex.choices, default=Sex.UNKNOWN, db_index=True)
    hatch_date = models.DateField(null=True, blank=True, db_index=True)
    hatch_date_approx = models.BooleanField(default=False)
    diet = models.CharField(max_length=100, blank=True, db_index=True)
    breeding = models.CharField(max_length=100, blank=True)
    shipping = models.CharField(max_length=100, blank=True)
    exchange = models.CharField(max_length=30, blank=True)
    weight_grams = models.PositiveIntegerField(null=True, blank=True)
    description = models.TextField(blank=True)
    status = models.CharField(max_length=16, choices=Status.choices, default=Status.ACTIVE, db_index=True)
    created_at = models.DateTimeField(auto_now_add=True, db_index=True)
    updated_at = models.DateTimeField(auto_now=True)

    class Meta:
        ordering = ("-created_at",)
        indexes = [
            models.Index(fields=("status", "species", "city")),
            models.Index(fields=("status", "price")),
        ]

    def __str__(self):
        return f"{self.species} - {self.morph or 'без морфы'} ({self.pk})"


class ListingImage(models.Model):
    listing = models.ForeignKey(Listing, on_delete=models.CASCADE, related_name="images")
    image = models.ImageField(upload_to="listings/%Y/%m/")
    position = models.PositiveSmallIntegerField(default=0)
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        ordering = ("position", "id")


class Favorite(models.Model):
    user = models.ForeignKey(settings.AUTH_USER_MODEL, on_delete=models.CASCADE, related_name="favorites")
    listing = models.ForeignKey(Listing, on_delete=models.CASCADE, related_name="favorited_by")
    created_at = models.DateTimeField(auto_now_add=True)

    class Meta:
        constraints = [models.UniqueConstraint(fields=("user", "listing"), name="unique_user_favorite_listing")]
        ordering = ("-created_at",)
