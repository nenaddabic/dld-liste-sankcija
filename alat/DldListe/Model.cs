using System.Text.Json.Serialization;

namespace DldListe;

/// <summary>Jedno lice ili subjekat sa liste. Kratka imena polja čuvaju veličinu fajla (opis u README.md).</summary>
public sealed class Zapis
{
    /// <summary>Lista: UN, EU, OFAC, OFAC-NS, UK.</summary>
    [JsonPropertyName("l")] public string Lista { get; set; } = "";
    /// <summary>Oznaka na listi (UN referenca, EU broj, OFAC uid, UK UniqueID).</summary>
    [JsonPropertyName("i")] public string Oznaka { get; set; } = "";
    /// <summary>P = fizičko lice, E = pravno lice ili subjekat.</summary>
    [JsonPropertyName("t")] public string Tip { get; set; } = "";
    /// <summary>Ime i svi nadimci (prvo je glavno ime).</summary>
    [JsonPropertyName("n")] public List<string> Imena { get; set; } = new();
    /// <summary>Datumi rođenja: gggg-mm-dd ili samo godina.</summary>
    [JsonPropertyName("d")] public List<string> DatumiRodjenja { get; set; } = new();
    /// <summary>Državljanstvo ili država, kako je na listi (naziv ili dvoslovni kod).</summary>
    [JsonPropertyName("c")] public List<string> Drzave { get; set; } = new();
    /// <summary>Program ili režim sankcija.</summary>
    [JsonPropertyName("p")] public string Program { get; set; } = "";
    /// <summary>Datum uvrštenja na listu, ako postoji.</summary>
    [JsonPropertyName("o")] public string Uvrsten { get; set; } = "";
}

public sealed class ListaInfo
{
    [JsonPropertyName("kod")] public string Kod { get; set; } = "";
    [JsonPropertyName("naziv")] public string Naziv { get; set; } = "";
    [JsonPropertyName("izvor")] public string Izvor { get; set; } = "";
    /// <summary>Datum liste kako ga navodi izdavač (gggg-mm-dd).</summary>
    [JsonPropertyName("datumListe")] public string DatumListe { get; set; } = "";
    [JsonPropertyName("preuzeto")] public string Preuzeto { get; set; } = "";
    [JsonPropertyName("zapisa")] public int Zapisa { get; set; }
    [JsonPropertyName("sha256Izvora")] public string Sha256Izvora { get; set; } = "";
}

/// <summary>Sadržaj fajla liste.json.gz.</summary>
public sealed class ListeFajl
{
    [JsonPropertyName("format")] public int Format { get; set; } = 1;
    [JsonPropertyName("izdanje")] public string Izdanje { get; set; } = "";
    [JsonPropertyName("napravljeno")] public string Napravljeno { get; set; } = "";
    [JsonPropertyName("liste")] public List<ListaInfo> Liste { get; set; } = new();
    [JsonPropertyName("zapisi")] public List<Zapis> Zapisi { get; set; } = new();
}

/// <summary>Kratak opis koji Dld.exe čita svaki dan (stanje/manifest.json).</summary>
public sealed class Manifest
{
    [JsonPropertyName("format")] public int Format { get; set; } = 1;
    /// <summary>Kad je posljednji put uspješno provjereno da li su se liste promijenile (UTC).</summary>
    [JsonPropertyName("provjereno")] public string Provjereno { get; set; } = "";
    /// <summary>Izdanje (oznaka na GitHub-u) u kome je fajl sa trenutnim listama.</summary>
    [JsonPropertyName("izdanje")] public string Izdanje { get; set; } = "";
    [JsonPropertyName("izdanjeNapravljeno")] public string IzdanjeNapravljeno { get; set; } = "";
    [JsonPropertyName("fajl")] public string Fajl { get; set; } = "liste.json.gz";
    [JsonPropertyName("adresa")] public string Adresa { get; set; } = "";
    [JsonPropertyName("velicina")] public long Velicina { get; set; }
    /// <summary>SHA-256 otisak fajla liste.json.gz (provjera da fajl nije oštećen ili podmetnut).</summary>
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
    /// <summary>SHA-256 samih zapisa: ako je isti kao prethodni, novo izdanje se ne pravi.</summary>
    [JsonPropertyName("sadrzajSha256")] public string SadrzajSha256 { get; set; } = "";
    [JsonPropertyName("liste")] public List<ListaInfo> Liste { get; set; } = new();
    [JsonPropertyName("napomena")] public string Napomena { get; set; } =
        "Javne liste sankcija UN, EU, OFAC (SAD) i UK, sažete za program Dld (Studio DLD). Izvori su navedeni uz svaku listu.";
}
