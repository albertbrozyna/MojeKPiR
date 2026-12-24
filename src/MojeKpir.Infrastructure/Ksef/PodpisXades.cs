using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

namespace MojeKpir.Infrastructure.Ksef;

/// <summary>
/// Żądanie uwierzytelnienia KSeF podpisane XAdES-BES (podpis otaczany, exc-c14n, SHA-256; <c>auth/podpis-xades.md</c>). Skróty i podpis liczą klasy .NET;
/// ręcznie składamy tylko strukturę, bo <see cref="SignedXml"/> nie podpisuje właściwości XAdES ani kluczem EC.
/// </summary>
internal static class PodpisXades
{
    public const string NsAuth = "http://ksef.mf.gov.pl/auth/token/2.0";
    public const string NsDs = SignedXml.XmlDsigNamespaceUrl;
    public const string NsXades = "http://uri.etsi.org/01903/v1.3.2#";
    public const string EcdsaSha256 = "http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256";
    private const string IdPodpisu = "podpis";
    private const string IdWlasciwosci = "wlasciwosci";
    private const string TypWlasciwosci = "http://uri.etsi.org/01903#SignedProperties";

    public static byte[] ZadanieUwierzytelnienia(string wyzwanie, string nip, JawnePoswiadczenieKsef poswiadczenie, DateTimeOffset teraz)
    {
        using var cert = X509CertificateLoader.LoadCertificate(poswiadczenie.Certyfikat!);
        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        var korzen = doc.CreateElement("AuthTokenRequest", NsAuth);
        doc.AppendChild(korzen);
        Dodaj(korzen, "Challenge", NsAuth, wyzwanie);
        Dodaj(Dodaj(korzen, "ContextIdentifier", NsAuth), "Nip", NsAuth, nip);
        Dodaj(korzen, "SubjectIdentifierType", NsAuth, "certificateSubject");
        var skrotDokumentu = SHA256.HashData(Kanoniczny(korzen));

        var podpis = doc.CreateElement("ds", "Signature", NsDs);
        podpis.SetAttribute("Id", IdPodpisu);
        var wlasciwosci = Wlasciwosci(doc, cert, IdWlasciwosci, teraz);
        var rsa = cert.GetKeyAlgorithm() == "1.2.840.113549.1.1.1";
        var info = Dodaj(podpis, "SignedInfo");
        Algorytm(info, "CanonicalizationMethod", SignedXml.XmlDsigExcC14NTransformUrl);
        Algorytm(info, "SignatureMethod", rsa ? SignedXml.XmlDsigRSASHA256Url : EcdsaSha256);
        Referencja(info, string.Empty, null, skrotDokumentu, SignedXml.XmlDsigEnvelopedSignatureTransformUrl, SignedXml.XmlDsigExcC14NTransformUrl);
        Referencja(info, "#" + IdWlasciwosci, TypWlasciwosci, SHA256.HashData(Kanoniczny(wlasciwosci)), SignedXml.XmlDsigExcC14NTransformUrl);
        Dodaj(podpis, "SignatureValue", NsDs, Convert.ToBase64String(Podpisz(Kanoniczny(info), poswiadczenie.Klucz!, rsa)));
        Dodaj(Dodaj(Dodaj(podpis, "KeyInfo"), "X509Data"), "X509Certificate", NsDs, Convert.ToBase64String(cert.RawData));
        var kwalifikujace = doc.CreateElement("xades", "QualifyingProperties", NsXades);
        kwalifikujace.SetAttribute("Target", "#" + IdPodpisu);
        kwalifikujace.AppendChild(wlasciwosci);
        Dodaj(podpis, "Object").AppendChild(kwalifikujace);
        korzen.AppendChild(podpis);

        using var wynik = new MemoryStream();
        using (var w = XmlWriter.Create(wynik, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
        {
            doc.Save(w);
        }

        return wynik.ToArray();
    }

    private static XmlElement Wlasciwosci(XmlDocument doc, X509Certificate2 cert, string id, DateTimeOffset teraz)
    {
        var w = doc.CreateElement("xades", "SignedProperties", NsXades);
        w.SetAttribute("Id", id);
        var podpisu = Xades(w, "SignedSignatureProperties");
        Xades(podpisu, "SigningTime").InnerText = teraz.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var c = Xades(Xades(podpisu, "SigningCertificate"), "Cert");
        var skrot = Xades(c, "CertDigest");
        Algorytm(skrot, "DigestMethod", SignedXml.XmlDsigSHA256Url);
        Dodaj(skrot, "DigestValue", NsDs, Convert.ToBase64String(SHA256.HashData(cert.RawData)));
        var wystawca = Xades(c, "IssuerSerial");
        Dodaj(wystawca, "X509IssuerName", NsDs, cert.Issuer);
        Dodaj(wystawca, "X509SerialNumber", NsDs, new System.Numerics.BigInteger(cert.SerialNumberBytes.Span, isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture));
        return w;
    }

    private static byte[] Podpisz(byte[] dane, byte[] klucz, bool czyRsa)
    {
        if (czyRsa)
        {
            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(klucz, out _);
            return rsa.SignData(dane, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        using var ec = ECDsa.Create();
        ec.ImportPkcs8PrivateKey(klucz, out _);
        return ec.SignData(dane, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    /// <summary>Kanonizacja wyłączna elementu — nie zależy od otoczenia, więc element można kanonizować jako osobny dokument.</summary>
    internal static byte[] Kanoniczny(XmlElement element)
    {
        var osobny = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        osobny.AppendChild(osobny.ImportNode(element, deep: true));
        var t = new XmlDsigExcC14NTransform();
        t.LoadInput(osobny);
        using var strumien = (Stream)t.GetOutput(typeof(Stream));
        using var wynik = new MemoryStream();
        strumien.CopyTo(wynik);
        return wynik.ToArray();
    }

    private static void Referencja(XmlElement info, string uri, string? typ, byte[] skrot, params ReadOnlySpan<string> transformaty)
    {
        var r = Dodaj(info, "Reference");
        if (typ is not null)
        {
            r.SetAttribute("Type", typ);
        }

        r.SetAttribute("URI", uri);
        var t = Dodaj(r, "Transforms");
        foreach (var transformat in transformaty)
        {
            Algorytm(t, "Transform", transformat);
        }

        Algorytm(r, "DigestMethod", SignedXml.XmlDsigSHA256Url);
        Dodaj(r, "DigestValue", NsDs, Convert.ToBase64String(skrot));
    }

    private static void Algorytm(XmlElement rodzic, string nazwa, string algorytm) => Dodaj(rodzic, nazwa).SetAttribute("Algorithm", algorytm);

    private static XmlElement Xades(XmlElement rodzic, string nazwa) => (XmlElement)rodzic.AppendChild(rodzic.OwnerDocument.CreateElement("xades", nazwa, NsXades))!;

    private static XmlElement Dodaj(XmlElement rodzic, string nazwa, string ns = NsDs, string? tekst = null)
    {
        var e = ns == NsDs ? rodzic.OwnerDocument.CreateElement("ds", nazwa, ns) : rodzic.OwnerDocument.CreateElement(nazwa, ns);
        if (tekst is not null)
        {
            e.InnerText = tekst;
        }

        rodzic.AppendChild(e);
        return e;
    }
}
