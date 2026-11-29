namespace RimLang.Core.Common;

/// <summary>
/// Результат операции. Используется во всём приложении для передачи информации.
/// </summary>
public class OperationResult
{
    /// <summary>true — операция выполнена успешно, false — произошла ошибка.</summary>
    public bool IsSuccess { get; }

    /// <summary>Сообщение: при успехе — информация, при ошибке — описание проблемы.</summary>
    public string Message { get; }

    private OperationResult(bool isSuccess, string message)
    {
        IsSuccess = isSuccess;
        Message = message;
    }

    /// <summary>Создать результат успеха.</summary>
    public static OperationResult Ok(string message = "") => new(true, message);

    /// <summary>Создать результат ошибки.</summary>
    public static OperationResult Fail(string message) => new(false, message);
}