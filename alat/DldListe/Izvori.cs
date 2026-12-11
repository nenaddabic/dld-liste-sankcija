using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace DldListe;

/// <summary>Opis jednog izvora: odakle se preuzima, kako se zove fajl i kako se čita.</summary>
public sealed record Izvor(string Kod, string Naziv, string Adresa, string Fajl, int Najmanje,
    Func<string, (List<Zapis> Zapisi, string Datum)> Citaj);

public static class Izvori
{
    public static readonly Izvor[] Svi =
    {
        new("UN", "Savjet bezbjednosti UN — zbirna lista sankcija",
            "https://scsanctions.un.org/resources/xml/en/consolidated.xml", "un.xml", 500, CitajUn),
        new("EU", "Evropska unija — zbirna lista finansijskih sankcija (FSF)",
            "https://webgate.ec.europa.eu/fsd/fsf/public/files/xmlFullSanctionsList_1_1/content?token=dG9rZW4tMjAxNw", "eu.xml", 3000, CitajEu),
        new("OFAC", "SAD, OFAC — lista SDN",
            "https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/SDN.XML", "ofac_sdn.xml", 8000, f => CitajOfac(f, "OFAC")),
        new("OFAC-NS", "SAD, OFAC — zbirna lista ostalih (non-SDN)",
            "https://sanctionslistservice.ofac.treas.gov/api/PublicationPreview/exports/CONSOLIDATED.XML", "ofac_cons.xml", 100, f => CitajOfac(f, "OFAC-NS")),
        new("UK", "Ujedinjeno Kraljevstvo — UK Sanctions List",
            "https://sanctionslist.fcdo.gov.uk/docs/UK-Sanctions-List.xml", "uk.xml", 3000, CitajUk),
    };

    // ---------- pomoćno ----------

    static IEnumerable<XElement> Elementi(string fajl, string ime)
    {
        var podesavanja = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = true };
        using var r = XmlReader.Create(fajl, podesavanja);
        r.MoveToContent();
        while (!r.EOF)
        {
            if (r.NodeType == XmlNodeType.Element && r.LocalName == ime)
            {
                if (XNode.ReadFrom(r) is XElement e) yield return e;
            }
            else r.Read();
        }
    }

    static string? KorijenAtribut(string fajl, string atribut)
    {
        using var r = XmlReader.Create(fajl, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        r.MoveToContent();
        return r.GetAttribute(atribut);
    }

    static string? PrviTekst(string fajl, string ime)
    {
        using var r = XmlReader.Create(fajl, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        while (r.Read())
            if (r.NodeType == XmlNodeType.Element && r.LocalName == ime) return r.ReadElementContentAsString().Trim();
        return null;
    }

    static string T(XElement? e) => e == null ? "" : Regex.Replace(e.Value, @"\s+", " ").Trim();
    static XElement? Dijete(XElement e, string ime) => e.Elements().FirstOrDefault(x => x.Name.LocalName == ime);
    static IEnumerable<XElement> Potomci(XElement e, string ime) => e.Descendants().Where(x => x.Name.LocalName == ime);
    static string Spoji(params string?[] djelovi) => string.Join(" ", djelovi.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));

    static readonly string[] FormatiDatuma =
        { "yyyy-MM-dd", "dd/MM/yyyy", "d MMM yyyy", "dd MMM yyyy", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.fffK", "yyyy-MM-ddTHH:mm:ssK" };

    /// <summary>Datum u obliku gggg-mm-dd; ako je poznata samo godina, samo godina.</summary>
    public static string NormDatum(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = s.Trim();
        if (DateTime.TryParseExact(s, FormatiDatuma, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var d))
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (s.Length >= 10 && DateTime.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var g = Regex.Match(s, @"\b(1[89]\d\d|20\d\d)\b");
        return g.Success ? g.Value : "";
    }

    static Zapis? Napravi(string lista, string oznaka, string tip, IEnumerable<string> imena, IEnumerable<string> datumi,
        IEnumerable<string> drzave, string program, string uvrsten)
    {
        var im = imena.Select(x => Regex.Replace(x ?? "", @"\s+", " ").Trim().Trim(',').Trim())
                      .Where(x => x.Length > 1).Distinct().ToList();
        if (im.Count == 0) return null;
        return new Zapis
        {
            Lista = lista, Oznaka = oznaka.Trim(), Tip = tip, Imena = im,
            DatumiRodjenja = datumi.Select(NormDatum).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList(),
            Drzave = drzave.Select(x => (x ?? "").Trim()).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList(),
            Program = program.Trim(), Uvrsten = NormDatum(uvrsten)
        };
    }

    // ---------- UN ----------

    static (List<Zapis>, string) CitajUn(string fajl)
    {
        var l = new List<Zapis>();
        foreach (var (oznaka, tip) in new[] { ("INDIVIDUAL", "P"), ("ENTITY", "E") })
            foreach (var e in Elementi(fajl, oznaka))
            {
                var imena = new List<string> { Spoji(T(Dijete(e, "FIRST_NAME")), T(Dijete(e, "SECOND_NAME")), T(Dijete(e, "THIRD_NAME")), T(Dijete(e, "FOURTH_NAME"))) };
                imena.AddRange(Potomci(e, "ALIAS_NAME").Select(T));
                imena.Add(T(Dijete(e, "NAME_ORIGINAL_SCRIPT")));
                var datumi = Potomci(e, "INDIVIDUAL_DATE_OF_BIRTH").Select(b =>
                {
                    var d = T(Dijete(b, "DATE"));
                    if (d.Length > 0) return d;
                    var g = T(Dijete(b, "YEAR"));
                    return g.Length > 0 ? g : T(Dijete(b, "FROM_YEAR"));
                });
                var drzave = Potomci(e, "NATIONALITY").SelectMany(n => Potomci(n, "VALUE")).Select(T);
                var z = Napravi("UN", T(Dijete(e, "REFERENCE_NUMBER")) is { Length: > 0 } rf ? rf : T(Dijete(e, "DATAID")),
                    tip, imena, datumi, drzave, T(Dijete(e, "UN_LIST_TYPE")), T(Dijete(e, "LISTED_ON")));
                if (z != null) l.Add(z);
            }
        return (l, NormDatum(KorijenAtribut(fajl, "dateGenerated")));
    }

    // ---------- EU ----------

    static (List<Zapis>, string) CitajEu(string fajl)
    {
        var l = new List<Zapis>();
        foreach (var e in Elementi(fajl, "sanctionEntity"))
        {
            var vrsta = Dijete(e, "subjectType")?.Attribute("code")?.Value;
            string tip = vrsta == "person" ? "P" : "E";
            var imena = Potomci(e, "nameAlias").Select(a =>
            {
                var cijelo = a.Attribute("wholeName")?.Value;
                return string.IsNullOrWhiteSpace(cijelo)
                    ? Spoji(a.Attribute("firstName")?.Value, a.Attribute("middleName")?.Value, a.Attribute("lastName")?.Value)
                    : cijelo!;
            });
            var datumi = Potomci(e, "birthdate").Select(b => b.Attribute("birthdate")?.Value is { Length: > 0 } d ? d : b.Attribute("year")?.Value ?? "");
            var drzave = Potomci(e, "citizenship").Select(c => c.Attribute("countryIso2Code")?.Value is { Length: > 0 } k && k != "00" ? k : c.Attribute("countryDescription")?.Value ?? "");
            var reg = Dijete(e, "regulation");
            var z = Napravi("EU", e.Attribute("euReferenceNumber")?.Value is { Length: > 0 } rf ? rf : e.Attribute("logicalId")?.Value ?? "",
                tip, imena, datumi, drzave, reg?.Attribute("programme")?.Value ?? "", reg?.Attribute("publicationDate")?.Value ?? "");
            if (z != null) l.Add(z);
        }
        return (l, NormDatum(KorijenAtribut(fajl, "generationDate")));
    }

    // ---------- OFAC ----------

    static (List<Zapis>, string) CitajOfac(string fajl, string kod)
    {
        var l = new List<Zapis>();
        foreach (var e in Elementi(fajl, "sdnEntry"))
        {
            var vrsta = T(Dijete(e, "sdnType"));
            if (vrsta is "Vessel" or "Aircraft") continue; // brodovi i avioni nisu klijenti knjigovođa
            string tip = vrsta == "Individual" ? "P" : "E";
            var imena = new List<string> { Spoji(T(Dijete(e, "firstName")), T(Dijete(e, "lastName"))) };
            imena.AddRange(Potomci(e, "aka").Select(a => Spoji(T(Dijete(a, "firstName")), T(Dijete(a, "lastName")))));
            var datumi = Potomci(e, "dateOfBirthItem").Select(b => T(Dijete(b, "dateOfBirth")));
            var drzave = Potomci(e, "nationality").Concat(Potomci(e, "citizenship")).Select(n => T(Dijete(n, "country")));
            var program = string.Join(",", Potomci(e, "program").Select(T).Where(x => x.Length > 0));
            var z = Napravi(kod, T(Dijete(e, "uid")), tip, imena, datumi, drzave, program, "");
            if (z != null) l.Add(z);
        }
        // OFAC piše datum kao mjesec/dan/godina
        var objavljeno = PrviTekst(fajl, "Publish_Date");
        var datum = DateTime.TryParseExact(objavljeno, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : NormDatum(objavljeno);
        return (l, datum);
    }

    // ---------- UK ----------

    static (List<Zapis>, string) CitajUk(string fajl)
    {
        var l = new List<Zapis>();
        foreach (var e in Elementi(fajl, "Designation"))
        {
            var vrsta = T(Dijete(e, "IndividualEntityShip"));
            if (vrsta == "Ship") continue;
            string tip = vrsta == "Individual" ? "P" : "E";
            var imena = Potomci(e, "Name")
                .Where(n => n.Parent?.Name.LocalName == "Names")
                .Select(n => Spoji(Enumerable.Range(1, 6).Select(i => T(Dijete(n, "Name" + i))).ToArray())).ToList();
            imena.AddRange(Potomci(e, "NameNonLatinScript").Select(T));
            var datumi = Potomci(e, "DOB").Select(T);
            var drzave = Potomci(e, "Nationality").Select(T);
            var z = Napravi("UK", T(Dijete(e, "UniqueID")), tip, imena, datumi, drzave, T(Dijete(e, "RegimeName")), T(Dijete(e, "DateDesignated")));
            if (z != null) l.Add(z);
        }
        return (l, NormDatum(PrviTekst(fajl, "DateGenerated")));
    }
}
