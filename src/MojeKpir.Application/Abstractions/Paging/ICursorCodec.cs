namespace MojeKpir.Application.Abstractions.Paging;

/// <summary>Koduje i dekoduje kursor (podpis HMAC w Infrastructure, 01c). Zmanipulowany kursor → null.</summary>
public interface ICursorCodec
{
    string Encode(string payload);

    string? Decode(string cursor);
}
