# Liste sankcija za program Dld

Javne liste sankcija (UN, EU, SAD i UK) sažete u jedan mali fajl. Program **Dld** (Studio DLD d.o.o., Budva) preuzima ga svaki dan i lokalno, na računaru knjigovodstvene agencije, provjerava klijente i lica iz dosijea.

**U ovom repozitorijumu nema podataka klijenata.** Ovdje su samo javne liste, program koji ih sažima i javni ključ za provjeru potpisa. Dld.exe samo preuzima fajl; imena i PIB-ovi klijenata se nigdje ne šalju.

## Izvori

| Kod | Lista | Adresa |
|---|---|---|
| UN | Savjet bezbjednosti UN — zbirna lista sankcija | https://scsanctions.un.org/resources/xml/en/consolidated.xml |
| EU | Evropska unija — zbirna lista finansijskih sankcija (FSF) | https://webgate.ec.europa.eu/fsd/fsf/ |
| OFAC | SAD, Ministarstvo finansija (OFAC) — lista SDN | https://sanctionslistservice.ofac.treas.gov/ |
| OFAC-NS | SAD, OFAC — zbirna lista ostalih (non-SDN) | https://sanctionslistservice.ofac.treas.gov/ |
| UK | Ujedinjeno Kraljevstvo — UK Sanctions List | https://www.gov.uk/government/publications/the-uk-sanctions-list |

U Crnoj Gori, po Zakonu o restriktivnim mjerama, mjere UN-a važe odmah, a mjere EU kad ih uvede Vlada. Liste SAD i UK nisu obavezne, ali ih koriste banke, pa su uključene kao dodatne. Brodovi i avioni su izostavljeni.

UK lista: *Contains public sector information licensed under the Open Government Licence v3.0.*

## Kako radi

- Automatski posao (`.github/workflows/liste.yml`) radi **dva puta dnevno** (01:00 i 13:00 UTC). Preuzme liste, provjeri da nijedna nije prazna i da broj zapisa nije pao za više od 20 %, i napravi sažet fajl.
- **Novo izdanje** (Releases) pravi se samo kad se neka lista promijeni. Uz izdanje idu `liste.json.gz`, `manifest.json` i `manifest.sig`. Stara izdanja se ne brišu, pa se uvijek može dokazati koja lista je važila određenog dana.
- Posle svakog uspješnog preuzimanja upisuje se `stanje/manifest.json` (vrijeme provjere, trenutno izdanje, otisak fajla) sa potpisom `stanje/manifest.sig`.
- Ako posao ne uspije, GitHub šalje e-mail vlasniku repozitorijuma, a Dld.exe pokazuje koliko je lista stara.

## Šta radi Dld.exe

1. Preuzme `https://raw.githubusercontent.com/nenaddabic/dld-liste-sankcija/main/stanje/manifest.json` i `manifest.sig` (oko 3 KB).
2. Provjeri potpis javnim ključem (`kljuc/javni.xml`, ugrađen u program).
3. Ako je izdanje novo, preuzme `liste.json.gz` sa adrese iz manifesta (oko 1,3 MB) i provjeri SHA-256 otisak.
4. Sačuva fajl u `<PutBaze>\AML\Liste` i lokalno ponovo provjeri sva lica iz dosijea.

## Format `liste.json.gz`

JSON (UTF-8, gzip): `format`, `izdanje`, `napravljeno`, `liste` (kod, naziv, izvor, datum liste, broj zapisa, otisak izvornog fajla) i `zapisi`. Svaki zapis:

| Polje | Značenje |
|---|---|
| `l` | lista (UN, EU, OFAC, OFAC-NS, UK) |
| `i` | oznaka na listi |
| `t` | P = fizičko lice, E = pravno lice ili subjekat |
| `n` | ime i nadimci (prvo je glavno ime) |
| `d` | datumi rođenja (gggg-mm-dd ili godina) |
| `c` | državljanstvo ili država, kako je na listi |
| `p` | program ili režim sankcija |
| `o` | datum uvrštenja, ako postoji |

## Ručno pokretanje i provjera

```
dotnet run --project alat/DldListe -c Release -- --izlaz izlaz --stanje stanje --bez-potpisa
dotnet run --project alat/DldListe -c Release -- --provjeri izlaz --javni kljuc/javni.xml
```

Privatni ključ za potpis čuva se kao tajna `LISTE_KLJUC_PEM` u podešavanjima repozitorijuma i nije u kodu.

---

Program je alat za evidenciju provjere; konačnu ocjenu da li je lice na listi donosi obveznik. © Studio DLD d.o.o., Budva.
