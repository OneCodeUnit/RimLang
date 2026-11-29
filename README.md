# RimLang

Инструменты для работы с локализацией RimWorld.

## Сборка и тесты

Из корня репозитория на Windows, macOS или Linux с установленным SDK .NET 11:

```sh
dotnet restore RimLang.slnx
dotnet build RimLang.slnx --configuration Release --no-restore
dotnet test RimLang.slnx --configuration Release --no-build
```

[Исходники и лицензии](docs/source-imports.md) · [План миграции](docs/migration-plan.md)
