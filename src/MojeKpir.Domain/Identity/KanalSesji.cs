namespace MojeKpir.Domain.Identity;

/// <summary>Kanał uwierzytelnienia sesji: token (klienci API) lub cookie (BFF, etap 02f).</summary>
public enum KanalSesji
{
    Token = 1,
    Cookie = 2,
}
