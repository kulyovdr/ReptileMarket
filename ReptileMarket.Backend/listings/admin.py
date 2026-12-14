from django.contrib import admin

from .models import Favorite, Listing, ListingImage


class ListingImageInline(admin.TabularInline):
    model = ListingImage
    extra = 0


@admin.register(Listing)
class ListingAdmin(admin.ModelAdmin):
    list_display = ("id", "species", "morph", "price", "city", "seller", "status", "created_at")
    list_filter = ("status", "species", "sex", "city", "diet")
    search_fields = ("species", "morph", "city", "seller__username")
    inlines = (ListingImageInline,)


admin.site.register(Favorite)
