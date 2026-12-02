namespace AquaDeck.Core.Devices;

/// <summary>
/// Результат CONNECT по USB: або IP, або код помилки плати (wl_status_t).
/// Код потрібен, щоб людина побачила «невірний пароль», а не «мережа далеко».
/// </summary>
public sealed record ConnectResult(string? Ip, int ErrorCode)
{
    /// <summary>Плата взагалі не відповіла на команду (немає порту, таймаут).</summary>
    public const int NoAnswer = -1;

    public bool Ok => Ip is not null;

    public static ConnectResult Success(string ip) => new(ip, 0);

    public static ConnectResult Failure(int errorCode) => new(null, errorCode);
}
