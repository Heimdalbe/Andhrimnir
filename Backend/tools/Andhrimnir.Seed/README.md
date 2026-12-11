# Testdata laden

Pas eerst de lokale EF-migraties toe op een aparte database waarvan de naam eindigt op `_test`. Stel `DB_CONNECTION` in voor die database en `ANDHRIMNIR_SEED_CODE` voor de testaccounts. Voer vanuit de repo uit:

```sh
ASPNETCORE_ENVIRONMENT=Testing dotnet run --project Backend/tools/Andhrimnir.Seed
```

Meld aan als klant, keuken, kassa of beheer met het bijbehorende adres op `@andhrimnir.test`. Een tweede run vult ontbrekende testrecords aan en bewaart de bestaande saldi en voorraad.
