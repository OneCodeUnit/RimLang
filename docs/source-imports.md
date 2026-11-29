# Исходники и лицензии

| Репозиторий | Ревизия | Перенесённые файлы |
| --- | --- | --- |
| RimLang.Core | [`d439e6c`](https://github.com/OneCodeUnit/RimLang.Core/tree/d439e6c8531277952ee592cd0f92ffe68a79bd98) | Исходники библиотеки в `src/RimLang.Core`, исходные тесты и XML в `tests/RimLang.Core.Tests`. |
| RimLang.ModKit | [`acba799`](https://github.com/OneCodeUnit/RimLang.ModKit/tree/acba799b8d846b91b5238fa540b8e3c173725259) | `Logic/*.cs` в `src/RimLang.Application/ModKit/Logic`, исходные тесты в `tests/RimLang.ModKit.Tests`. |
| RimLang.UpdateGameText | [`aff5d41`](https://github.com/OneCodeUnit/RimLang.UpdateGameText/tree/aff5d4197f9497b9245da89ebb6ebd62f6daf19b) | `Logic/*.cs` и `GameTextSettings.cs` в `src/RimLang.Application/UpdateGameText`, исходные тесты в `tests/RimLang.UpdateGameText.Tests`. |

В RimLang.ModKit и RimLang.UpdateGameText указан Apache License 2.0. Текст обеих лицензий соответствует корневому [LICENSE](../LICENSE). В зафиксированной ревизии RimLang.Core отдельного файла лицензии нет. Пространства имён, комментарии и форматы данных импортированного кода сохранены. LiteDB остаётся зависимостью NuGet исходной версии.

Тайм-ауты HTTP-клиентов из прежних точек входа перенесены в `ApplicationComposition`. Каталог новых настроек задаётся там же. Формы WinForms и их ресурсы остаются в исходных репозиториях.
