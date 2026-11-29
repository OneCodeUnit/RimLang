namespace RimLang.Core.Settings;

/// <summary>
/// Настройки приложения. Скрывает конкретный способ хранения (сейчас ApplicationSettingsBase).
/// </summary>
public interface IAppSettings
{
    /// <summary>SHA последнего установленного перевода.</summary>
    string Sha { get; set; }

    /// <summary>Репозиторий перевода, например "Ludeon/RimWorld-ru".</summary>
    string Repo { get; set; }

    /// <summary>Название языковой папки, например "Russian (GitHub)".</summary>
    string Language { get; set; }

    /// <summary>Путь к папке с игрой.</summary>
    string SavedDirectory { get; set; }

    /// <summary>Последняя активная вкладка (индекс).</summary>
    int LastTab { get; set; }

    /// <summary>Включена ли автоматическая проверка обновлений.</summary>
    bool IsAutoUpdateActive { get; set; }

    /// <summary>Дата последней проверки обновлений.</summary>
    DateTime LastCheckDate { get; set; }

    /// <summary>Путь к последней использованной базе данных.</summary>
    string SavedDb { get; set; }

    /// <summary>Признак первого запуска приложения.</summary>
    bool FirstLaunch { get; set; }

    /// <summary>Сохраняет все настройки.</summary>
    void Save();
}