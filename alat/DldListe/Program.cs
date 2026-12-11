using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DldListe;

// Upotreba:
//   DldListe --izlaz izlaz --stanje stanje [--ulaz folder] [--bez-potpisa] [--dozvoli-pad]
//       preuzme liste (ili ih čita iz --ulaz), napravi liste.json.gz, manifest.json i manifest.sig
//   DldListe --novi-kljuc folder
//       napravi par ključeva za potpis (privatni čuvati van repozitorijuma!)
//   DldListe --provjeri folder --javni kljuc/javni.xml
//       provjeri potpis manifesta i otisak fajla, isto kao Dld.exe

var arg = Argumenti.Procitaj(args);
try
{
    if (arg.Ima("novi-kljuc")) return Kljucevi.Napravi(arg.Vrijednost("novi-kljuc")!);
    if (arg.Ima("provjeri")) return Provjera.Pokreni(arg.Vrijednost("provjeri")!, arg.Vrijednost("javni") ?? "kljuc/javni.xml");
    return await Sazimanje.Pokreni(arg);
}
catch (Exception ex)
{
    Console.Error.WriteLine("GREŠKA: " + ex.Message);
    return 1;
}

sealed class Argumenti
{
    readonly Dictionary<string, string?> _v = new(StringComparer.OrdinalIgnoreCase);
    public static Argumenti Procitaj(string[] a)
    {
        var r = new Argumenti();
        for (int i = 0; i < a.Length; i++)
        {
            if (!a[i].StartsWith("--")) continue;
            var k = a[i][2..];
            string? v = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? a[++i] : null;
            r._v[k] = v;
        }
        return r;
    }
    public bool Ima(string k) => _v.ContainsKey(k);
    public string? Vrijednost(string k) => _v.TryGetValue(k, out var v) ? v : null;
}

static class Json
{
    public static readonly JsonSerializerOptions Kratko = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // ćirilica, arapski i č/ć ostaju čitljivi
        WriteIndented = false
    };
    public static readonly JsonSerializerOptions Citljivo = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true
    };
}

static class Otisak
{
    public static string Sha256(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
}

static class Sazimanje
{
    public static async Task<int> Pokreni(Argumenti arg)
    {
        string izlaz = arg.Vrijednost("izlaz") ?? "izlaz";
        string stanje = arg.Vrijednost("stanje") ?? "stanje";
        string? ulaz = arg.Vrijednost("ulaz");
        string repo = Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") is { Length: > 0 } g ? g : (arg.Vrijednost("repo") ?? "nenaddabic/dld-liste-sankcija");
        Directory.CreateDirectory(izlaz);
        string preuzeto = Path.Combine(izlaz, "izvori");
        Directory.CreateDirectory(preuzeto);

        var sada = DateTime.UtcNow;
        string sadaTekst = sada.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        Manifest? prethodni = null;
        var putPrethodnog = Path.Combine(stanje, "manifest.json");
        if (File.Exists(putPrethodnog))
            prethodni = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(putPrethodnog));

        using var http = NapraviKlijenta();
        var sviZapisi = new List<Zapis>();
        var info = new List<ListaInfo>();
        foreach (var izv in Izvori.Svi)
        {
            string fajl = Path.Combine(preuzeto, izv.Fajl);
            if (ulaz != null) File.Copy(Path.Combine(ulaz, izv.Fajl), fajl, true);
            else await Preuzmi(http, izv.Adresa, fajl);

            var (zapisi, datum) = izv.Citaj(fajl);
            Console.WriteLine($"{izv.Kod,-8} {zapisi.Count,6} zapisa, lista od {datum}");
            if (zapisi.Count < izv.Najmanje)
                throw new InvalidOperationException($"{izv.Kod}: samo {zapisi.Count} zapisa (očekivano bar {izv.Najmanje}). Moguće da se promijenio format liste.");
            var stara = prethodni?.Liste.FirstOrDefault(x => x.Kod == izv.Kod);
            if (stara != null && zapisi.Count < stara.Zapisa * 0.8 && !arg.Ima("dozvoli-pad"))
                throw new InvalidOperationException($"{izv.Kod}: broj zapisa pao sa {stara.Zapisa} na {zapisi.Count} (više od 20 %). Provjeriti ručno; za namjerno objavljivanje pokrenuti sa --dozvoli-pad.");

            sviZapisi.AddRange(zapisi);
            info.Add(new ListaInfo
            {
                Kod = izv.Kod, Naziv = izv.Naziv, Izvor = izv.Adresa, DatumListe = datum, Preuzeto = sadaTekst,
                Zapisa = zapisi.Count, Sha256Izvora = Otisak.Sha256(File.ReadAllBytes(fajl))
            });
        }

        // Otisak samih zapisa (bez datuma preuzimanja): od njega zavisi da li se pravi novo izdanje.
        sviZapisi = sviZapisi.OrderBy(z => z.Lista, StringComparer.Ordinal).ThenBy(z => z.Oznaka, StringComparer.Ordinal)
                             .ThenBy(z => z.Imena[0], StringComparer.Ordinal).ToList();
        string sadrzajSha = Otisak.Sha256(JsonSerializer.SerializeToUtf8Bytes(sviZapisi, Json.Kratko));
        bool promjena = prethodni == null || prethodni.SadrzajSha256 != sadrzajSha;

        var m = new Manifest { Provjereno = sadaTekst, SadrzajSha256 = sadrzajSha, Liste = info };
        string fajlListe = Path.Combine(izlaz, "liste.json.gz");
        if (promjena)
        {
            m.Izdanje = "liste-" + sada.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
            m.IzdanjeNapravljeno = sadaTekst;
            var lf = new ListeFajl { Izdanje = m.Izdanje, Napravljeno = sadaTekst, Liste = info, Zapisi = sviZapisi };
            var json = JsonSerializer.SerializeToUtf8Bytes(lf, Json.Kratko);
            using (var fs = File.Create(fajlListe))
            using (var gz = new GZipStream(fs, CompressionLevel.SmallestSize))
                gz.Write(json);
            var bajtovi = File.ReadAllBytes(fajlListe);
            m.Velicina = bajtovi.Length;
            m.Sha256 = Otisak.Sha256(bajtovi);
            m.Adresa = $"https://github.com/{repo}/releases/download/{m.Izdanje}/liste.json.gz";
            Console.WriteLine($"NOVO IZDANJE {m.Izdanje}: {sviZapisi.Count} zapisa, {bajtovi.Length / 1024.0 / 1024.0:0.00} MB");
        }
        else
        {
            m.Izdanje = prethodni!.Izdanje;
            m.IzdanjeNapravljeno = prethodni.IzdanjeNapravljeno;
            m.Velicina = prethodni.Velicina;
            m.Sha256 = prethodni.Sha256;
            m.Adresa = prethodni.Adresa;
            if (File.Exists(fajlListe)) File.Delete(fajlListe);
            Console.WriteLine($"Bez promjene zapisa; ostaje izdanje {m.Izdanje}.");
        }

        var manifestBajtovi = JsonSerializer.SerializeToUtf8Bytes(m, Json.Citljivo);
        File.WriteAllBytes(Path.Combine(izlaz, "manifest.json"), manifestBajtovi);

        var pem = Environment.GetEnvironmentVariable("LISTE_KLJUC_PEM");
        if (string.IsNullOrWhiteSpace(pem))
        {
            if (!arg.Ima("bez-potpisa")) throw new InvalidOperationException("Nema ključa za potpis (LISTE_KLJUC_PEM).");
            Console.WriteLine("Upozorenje: manifest nije potpisan (--bez-potpisa).");
        }
        else
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            var potpis = rsa.SignData(manifestBajtovi, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            File.WriteAllText(Path.Combine(izlaz, "manifest.sig"), Convert.ToBase64String(potpis));
        }

        File.WriteAllText(Path.Combine(izlaz, "opis.md"), Opis(m, sviZapisi.Count), new UTF8Encoding(false));

        var ghOut = Environment.GetEnvironmentVariable("GITHUB_OUTPUT");
        if (!string.IsNullOrEmpty(ghOut))
            File.AppendAllText(ghOut, $"promjena={(promjena ? "true" : "false")}\nizdanje={m.Izdanje}\nprovjereno={sadaTekst}\n");
        return 0;
    }

    static string Opis(Manifest m, int ukupno)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Liste sankcija sažete za program Dld (Studio DLD). Ukupno {ukupno} zapisa (fizička i pravna lica; bez brodova i aviona).");
        sb.AppendLine();
        sb.AppendLine("| Lista | Datum liste | Zapisa |");
        sb.AppendLine("|---|---|---|");
        foreach (var l in m.Liste) sb.AppendLine($"| {l.Naziv} | {l.DatumListe} | {l.Zapisa} |");
        sb.AppendLine();
        sb.AppendLine($"Preuzeto {m.Provjereno}. SHA-256 fajla liste.json.gz: `{m.Sha256}`.");
        return sb.ToString();
    }

    static HttpClient NapraviKlijenta()
    {
        var h = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = true };
        var c = new HttpClient(h) { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("dld-liste-sankcija/1.0 (+https://github.com/nenaddabic/dld-liste-sankcija)");
        return c;
    }

    static async Task Preuzmi(HttpClient c, string adresa, string fajl)
    {
        Exception? zadnja = null;
        int[] cekaj = { 0, 20, 60 };
        foreach (var s in cekaj)
        {
            if (s > 0) await Task.Delay(TimeSpan.FromSeconds(s));
            try
            {
                using var r = await c.GetAsync(adresa, HttpCompletionOption.ResponseHeadersRead);
                r.EnsureSuccessStatusCode();
                await using var ulaz = await r.Content.ReadAsStreamAsync();
                await using var izlaz = File.Create(fajl);
                await ulaz.CopyToAsync(izlaz);
                return;
            }
            catch (Exception ex) { zadnja = ex; Console.WriteLine($"Pokušaj nije uspio ({adresa}): {ex.Message}"); }
        }
        throw new InvalidOperationException($"Preuzimanje nije uspjelo: {adresa}", zadnja);
    }
}

static class Kljucevi
{
    public static int Napravi(string folder)
    {
        Directory.CreateDirectory(folder);
        using var rsa = RSA.Create(3072);
        File.WriteAllText(Path.Combine(folder, "privatni.pem"), rsa.ExportPkcs8PrivateKeyPem());
        File.WriteAllText(Path.Combine(folder, "javni.pem"), rsa.ExportSubjectPublicKeyInfoPem());
        File.WriteAllText(Path.Combine(folder, "javni.xml"), rsa.ToXmlString(false)); // za Dld.exe (.NET Framework)
        Console.WriteLine("Napravljeni ključevi u " + Path.GetFullPath(folder) + " (privatni.pem NE stavljati u repozitorijum).");
        return 0;
    }
}

static class Provjera
{
    public static int Pokreni(string folder, string javniXml)
    {
        var manifestBajtovi = File.ReadAllBytes(Path.Combine(folder, "manifest.json"));
        var potpis = Convert.FromBase64String(File.ReadAllText(Path.Combine(folder, "manifest.sig")).Trim());
        using var rsa = RSA.Create();
        rsa.FromXmlString(File.ReadAllText(javniXml));
        bool ok = rsa.VerifyData(manifestBajtovi, potpis, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Console.WriteLine("Potpis manifesta: " + (ok ? "ispravan" : "NEISPRAVAN"));
        if (!ok) return 2;

        var m = JsonSerializer.Deserialize<Manifest>(manifestBajtovi)!;
        var fajl = Path.Combine(folder, m.Fajl);
        if (File.Exists(fajl))
        {
            var sha = Otisak.Sha256(File.ReadAllBytes(fajl));
            Console.WriteLine("Otisak fajla liste.json.gz: " + (sha == m.Sha256 ? "ispravan" : "NEISPRAVAN"));
            if (sha != m.Sha256) return 3;
            using var gz = new GZipStream(File.OpenRead(fajl), CompressionMode.Decompress);
            var lf = JsonSerializer.Deserialize<ListeFajl>(gz)!;
            Console.WriteLine($"Izdanje {lf.Izdanje}: {lf.Zapisi.Count} zapisa; " + string.Join(", ", lf.Liste.Select(l => $"{l.Kod} {l.Zapisa} ({l.DatumListe})")));
        }
        else Console.WriteLine("Fajl liste.json.gz nije u folderu (provjeren samo manifest).");
        return 0;
    }
}
