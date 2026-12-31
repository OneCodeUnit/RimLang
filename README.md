# RimLang

Инструменты для работы с локализацией RimWorld.

## Сборка и тесты

Из корня репозитория на Windows, macOS или Linux с установленным SDK .NET 11 выполните следующие команды. На macOS для сборки меню также нужны Xcode Command Line Tools (`xcode-select --install`).

```sh
dotnet restore RimLang.slnx
dotnet build RimLang.slnx --configuration Release --no-restore
dotnet test RimLang.slnx --configuration Release --no-build
```

Для браузерных тестов Chromium, Firefox и WebKit установите PowerShell 7 и запустите:

```sh
dotnet build tests/RimLang.Browser.Tests/RimLang.Browser.Tests.csproj --configuration Release
pwsh tests/RimLang.Browser.Tests/bin/Release/net11.0/playwright.ps1 install --only-shell chromium firefox webkit
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=chromium
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=firefox
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=webkit
```

На Linux добавьте к команде установки браузеров `--with-deps`. По умолчанию Playwright запускает Chromium.

На macOS в графическом сеансе разрешите автоматизацию Safari командой `safaridriver --enable`. После сборки браузерных тестов выполните отдельную проверку через Selenium и системный SafariDriver.

```sh
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=safari --filter FullyQualifiedName~SafariBrowserTests
```

Safari доступен для локальной проверки. В матрице `verify` CI собирает решение и запускает тесты на трёх ОС. В том же задании на macOS проверяется меню AppKit, на Linux — запуск без панели, трей X11 и индикатор Wayland, на Windows — веб-интерфейс в Chromium, Firefox и WebKit.

## Релизные пакеты

Только при публикации релиза на GitHub после успешных проверок CI собирает [пакеты со встроенным .NET](docs/local-host.md#релизные-пакеты) для Windows x64, macOS ARM64 и Linux x64. Архивы доступны в артефактах соответствующего запуска GitHub Actions в течение 14 дней.

## Запуск

Для автоматического входа назначьте браузер обработчиком файлов HTML. RimLang открывает [временную страницу входа](docs/local-host.md#локальный-доступ) и передаёт браузеру только путь к ней.

```sh
dotnet run --project src/RimLang.Web
```

Для запуска со значком в строке меню macOS выполните

```sh
dotnet run --project src/RimLang.MacOS
```

Щелчок открывает RimLang в браузере. Правый щелчок или Control‑щелчок показывает меню с командами «Открыть RimLang» и «Выход».

Для Linux используется одна команда независимо от рабочего стола.

```sh
dotnet run --project src/RimLang.Linux
```

Если панель поддерживает значки, в меню доступны «Открыть RimLang» и «Выход». Без трея повторный запуск откроет новую вкладку. Для завершения сервера нажмите «Выйти» в браузере.

[Запуск на Linux, macOS и Windows, поставка и VS Code](docs/local-host.md) · [Перенос настроек из WinForms](docs/settings.md) · [Перевод игры](docs/game-update.md)
