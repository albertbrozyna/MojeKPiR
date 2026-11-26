namespace MojeKpir.Domain.SharedKernel.Vat;

/// <summary>Rodzaj stawki VAT. Lista wariantów zostanie potwierdzona w 06a/08b (FA(3), JPK_V7).</summary>
public enum RodzajStawkiVat
{
    Procentowa = 1,
    Zwolniona,
    NiePodlega,
    OdwrotneObciazenie,
    ZeroKrajowa,
    ZeroWdt,
    ZeroEksport,
}
