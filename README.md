# RimLang

Инструменты для работы с локализацией RimWorld.

## Сборка и тесты

Из корня репозитория на Windows, macOS или Linux с установленным SDK .NET 11:

```sh
dotnet restore RimLang.slnx
dotnet build RimLang.slnx --configuration Release --no-restore
dotnet test RimLang.slnx --configuration Release --no-build
```

## Запуск

```sh
dotnet run --project src/RimLang.Web
```

[Запуск из VS Code и в трее Windows](docs/local-host.md) · [Перевод игры](docs/game-update.md) · [План миграции](docs/migration-plan.md)
