import json
import time
from datetime import timedelta
from urllib.parse import urlencode
from urllib.request import Request, urlopen

from django.contrib.auth import get_user_model
from django.core.files.base import ContentFile
from django.core.management.base import BaseCommand
from django.utils import timezone
from PIL import Image, UnidentifiedImageError

from listings.models import Listing, ListingImage


USER_AGENT = "ReptileMarketDemoCatalog/1.0 (local development seed command)"
ALLOWED_LICENSES = {"cc0", "cc-by", "cc-by-sa"}

# Each entry matches a species category already linked from the frontend home page.
ANIMALS = [
    ("Гемитеконникс", "Hemidactylus frenatus", "Обычная окраска", 3500, "Насекомые"),
    ("Эублефар", "Eublepharis macularius", "Normal", 8000, "Насекомые"),
    ("Бананоед", "Correlophus ciliatus", "Dalmatian", 12000, "Пюре и насекомые"),
    ("Фельзума", "Phelsuma grandis", "Green", 9000, "Насекомые"),
    ("Королевский питон", "Python regius", "Normal", 18000, "Грызуны"),
    ("Бородатая агама", "Pogona vitticeps", "Normal", 10000, "Насекомые и зелень"),
    ("Маисовый полоз", "Pantherophis guttatus", "Amelanistic", 7000, "Грызуны"),
    ("Йеменский хамелеон", "Chamaeleo calyptratus", "High yellow", 14000, "Насекомые"),
    ("Королевская змея", "Lampropeltis getula", "Normal", 8500, "Грызуны"),
    ("Токи", "Gekko gecko", "Normal", 6000, "Насекомые"),
    ("Нефрус", "Nephrurus wheeleri", "Normal", 16000, "Насекомые"),
    ("Черепахи", "Trachemys scripta", "Красноухая", 5000, "Гранулы и зелень"),
]


def get_json(url):
    request = Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    with urlopen(request, timeout=25) as response:
        return json.loads(response.read().decode("utf-8"))


def find_image(scientific_name):
    query = urlencode({"q": scientific_name, "per_page": 5})
    taxon_result = get_json(f"https://api.inaturalist.org/v1/taxa/autocomplete?{query}")
    exact = next(
        (taxon for taxon in taxon_result.get("results", []) if taxon.get("name", "").casefold() == scientific_name.casefold()),
        None,
    )
    if exact is None:
        raise ValueError(f"iNaturalist не нашёл таксон {scientific_name}")

    time.sleep(0.5)
    query = urlencode({
        "taxon_id": exact["id"],
        "photos": "true",
        "license": ",".join(sorted(ALLOWED_LICENSES)),
        "order_by": "created_at",
        "order": "desc",
        "per_page": 5,
    })
    observations = get_json(f"https://api.inaturalist.org/v1/observations?{query}")
    for observation in observations.get("results", []):
        for photo in observation.get("photos", []):
            if photo.get("license_code") not in ALLOWED_LICENSES:
                continue
            image_url = photo.get("url", "").replace("/square.", "/medium.")
            if image_url:
                return image_url, photo.get("attribution", "iNaturalist contributor"), photo["license_code"], observation["id"]
    raise ValueError(f"Для {scientific_name} не найдено фото с лицензией CC0/CC BY/CC BY-SA")


def download_image(url):
    request = Request(url, headers={"User-Agent": USER_AGENT})
    with urlopen(request, timeout=30) as response:
        content = response.read(10 * 1024 * 1024 + 1)
    if len(content) > 10 * 1024 * 1024:
        raise ValueError("Изображение больше 10 МБ")
    try:
        with Image.open(ContentFile(content)) as image:
            image.verify()
    except (UnidentifiedImageError, OSError) as exc:
        raise ValueError("Источник вернул файл, который не распознан как изображение") from exc
    return content


class Command(BaseCommand):
    help = "Creates one demo listing with an openly licensed reference photo for every frontend species category."

    def handle(self, *args, **options):
        User = get_user_model()
        seller, created = User.objects.get_or_create(
            username="demo-seller",
            defaults={
                "email": "demo-seller@reptilemarket.local",
                "first_name": "Демо-заводчик",
                "city": "Москва",
                "bio": "Демонстрационный профиль для тестирования каталога.",
            },
        )
        if created:
            seller.set_unusable_password()
            seller.save(update_fields=("password",))

        added_images = 0
        for index, (species, scientific_name, morph, price, diet) in enumerate(ANIMALS):
            listing = Listing.objects.filter(seller=seller, species=species, morph=morph).first()
            if listing is None:
                listing = Listing(seller=seller, species=species, morph=morph)
            previous_attribution = next(
                (line for line in listing.description.splitlines() if line.startswith("Источник: iNaturalist")),
                None,
            )
            listing.price = price
            listing.city = "Москва"
            listing.address = "Москва"
            listing.sex = Listing.Sex.FEMALE if index % 2 == 0 else Listing.Sex.MALE
            listing.hatch_date = timezone.localdate() - timedelta(days=90 + index * 12)
            listing.diet = diet
            listing.breeding = "Разведение в неволе"
            listing.shipping = "Самовывоз или обсуждение с продавцом"
            listing.description = (
                "ТЕСТОВОЕ ОБЪЯВЛЕНИЕ: карточка предназначена только для проверки каталога, "
                "животное не выставлено на продажу. Иллюстрация вида: iNaturalist, "
                "фото автора и лицензия указаны ниже."
            )
            listing.status = Listing.Status.ACTIVE
            if previous_attribution:
                listing.description += f"\n{previous_attribution}"
            listing.save()

            if listing.images.exists():
                self.stdout.write(f"Объявление уже имеет фото: {species}")
                continue

            try:
                image_url, attribution, license_code, observation_id = find_image(scientific_name)
                time.sleep(0.5)
                image_content = download_image(image_url)
                image_name = f"demo-{listing.pk}.jpg"
                image = ListingImage(listing=listing, position=0)
                image.image.save(image_name, ContentFile(image_content), save=True)
                listing.description += (
                    f"\nИсточник: iNaturalist observation https://www.inaturalist.org/observations/{observation_id}; "
                    f"{attribution}; лицензия {license_code.upper()}."
                )
                listing.save(update_fields=("description", "updated_at"))
                added_images += 1
                self.stdout.write(self.style.SUCCESS(f"Добавлено фото: {species} ({license_code})"))
            except Exception as exc:
                self.stderr.write(self.style.WARNING(f"Фото для {species} не загружено: {exc}"))

            time.sleep(0.5)

        self.stdout.write(self.style.SUCCESS(
            f"Готово: обработано {len(ANIMALS)} категорий; загружено новых фото: {added_images}. "
            "Объявления помечены как тестовые."
        ))
