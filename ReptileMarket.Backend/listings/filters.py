import django_filters

from .models import Listing


class ListingFilter(django_filters.FilterSet):
    min_price = django_filters.NumberFilter(field_name="price", lookup_expr="gte")
    max_price = django_filters.NumberFilter(field_name="price", lookup_expr="lte")
    min_age_months = django_filters.NumberFilter(method="filter_min_age")
    max_age_months = django_filters.NumberFilter(method="filter_max_age")

    class Meta:
        model = Listing
        fields = ("species", "morph", "sex", "city", "diet", "status", "seller")

    def filter_min_age(self, queryset, name, value):
        from datetime import date, timedelta
        return queryset.filter(hatch_date__lte=date.today() - timedelta(days=value * 30))

    def filter_max_age(self, queryset, name, value):
        from datetime import date, timedelta
        return queryset.filter(hatch_date__gte=date.today() - timedelta(days=(value + 1) * 30))
