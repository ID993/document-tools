# Document Tools

**Document Tools** je Windows x64 desktop aplikacija za praktičnu obradu PDF dokumenata, skeniranih arhivskih zapisa i velikih karata. Projekt je nastao iz stvarnog radnog procesa u kojem se često ponavljaju isti zadaci: dodavanje vodenog žiga, izdvajanje ili podjela PDF stranica, pregled velikih skenova, precizno cropanje te ručna obrada iznimki koje nije sigurno automatizirati.

Aplikacija objedinjuje **brze jednokratne operacije**, **skupnu konverziju JPEG datoteka u PDF** i **vizualni editor** u jednom alatu, bez potrebe za otvaranjem zasebnog grafičkog ili PDF programa za svaki korak.

Aktualna verzija: **v1.3.0**.

## Problem koji projekt rješava

Kod digitaliziranih arhivskih i tehničkih dokumenata tipičan workflow često uključuje velik broj datoteka i puno ručnih, ponavljajućih koraka. Primjeri su:

- dodavanje istog vodenog žiga na slike ili PDF dokumente
- izdvajanje jedne stranice iz višestraničnog PDF-a
- podjela dvostruke PDF stranice na lijevu i desnu polovicu
- skupna konverzija velikog broja JPEG snimaka u zasebne jednostranične PDF-ove
- rad s folderom od velikog broja jednostraničnih PDF-ova
- pregled vrlo velikih TIFF karata bez rada isključivo na smanjenom previewu
- izrezivanje A-formata ili proizvoljnog područja iz skena
- ručna obrada nestandardnih stranica, npr. dokumenta s dodatnim listićem uz rub
- spremanje više različitih izreza iz istog izvornika bez destruktivne izmjene originala

Cilj aplikacije je smanjiti broj ručnih koraka, zadržati kontrolu nad kvalitetom izlaza i originalne datoteke ostaviti netaknute.

## Glavne funkcionalnosti

### Brza obrada

Početni prozor služi za jednostavne operacije nad pojedinačnom datotekom:

- dodavanje vodenog žiga na JPG, JPEG, PNG i PDF
- podešavanje opacityja vodenog žiga
- izdvajanje pojedinačne PDF stranice i dodavanje vodenog žiga
- podjela odabrane PDF stranice na lijevu i desnu polovicu
- drag-and-drop datoteke u aplikaciju

PDF split radi nad PDF stranicom direktno preko page/crop boxova; ne renderira cijelu stranicu u bitmapu samo radi podjele.

### Skupna konverzija JPEG u PDF

Od verzije v1.3.0 aplikacija sadrži zaseban alat `JPEG u PDF` za pretvaranje svih JPG/JPEG datoteka iz odabranog foldera u pojedinačne jednostranične PDF dokumente.

Funkcionalnosti:

- odabir ulaznog foldera kroz dijalog ili povlačenjem foldera (drag & drop)
- podrška za `.jpg` i `.jpeg` neovisno o velikim i malim slovima u ekstenziji
- automatski odabir podfoldera `PDF` unutar ulaznog foldera, uz mogućnost ručne promjene odredišta
- automatsko kreiranje izlaznog foldera pri pokretanju konverzije ako ne postoji
- jedan PDF po slici, uz zadržavanje osnovnog naziva datoteke
- prilagodba dimenzija PDF stranice proporcijama izvornog JPEG-a, bez nametanja A4 formata, margina ili smanjivanja rezolucije
- izravno učitavanje JPEG-a u PDFsharp bez ručnog ponovnog JPEG kodiranja
- preskakanje postojećih PDF-ova bez prepisivanja
- asinkrono izvršavanje obrade uz prikaz postotka napretka
- nastavak obrade nakon greške pojedine datoteke te završni pregled uspješnih, preskočenih i neuspješnih konverzija

Primjer strukture nakon konverzije sa zadanim odredištem:

```text
Skenovi/
├── 0001.jpg
├── 0002.jpeg
├── 0003.JPG
└── PDF/
    ├── 0001.pdf
    ├── 0002.pdf
    └── 0003.pdf
```

Izvorni JPEG-ovi ostaju netaknuti. Konverzija ne koristi profile kvalitete ručnog editora i ne dodaje vodeni žig. PDF stranica prilagođava se širini slike prema DPI podatku koji koristi PDFsharp, dok se visina određuje prema omjeru piksela. Pri različitim horizontalnim i vertikalnim DPI vrijednostima fizičke dimenzije ne moraju u potpunosti odgovarati izvorniku.

### Editor dokumenata i karata

Editor je namijenjen vizualnom radu sa slikama, skenovima i PDF dokumentima.

Podržani ulazni formati u editoru:

- PDF
- TIFF / TIF
- JPG / JPEG / JFIF
- PNG
- BMP
- GIF
- WebP

Editor može otvoriti **pojedinačnu datoteku** ili **cijeli folder podržanih datoteka**.

Kod foldera se koristi prirodno sortiranje naziva, pa se npr. `2.pdf` prikazuje prije `10.pdf`. Posebno je praktičan workflow s većim brojem jednostraničnih PDF-ova, ali podržani su i višestranični PDF i TIFF dokumenti.

### Navigacija kroz datoteke i stranice

Editor razlikuje dvije razine navigacije:

- trenutnu datoteku u otvorenom folderu
- trenutnu stranicu unutar višestranične datoteke

Primjeri:

```text
Folder sa 284 jednostranična PDF-a:
Datoteka: 17 / 284
Stranica: 1 / 1

Jedan višestranični PDF:
Stranica: 17 / 284

Folder s višestraničnim dokumentima:
Datoteka: 4 / 22
Stranica: 8 / 51
```

Popis datoteka nalazi se u zasebnom tabu i dvoklikom je moguće odmah prijeći na željeni dokument.

## Crop i pregled

### A-formati

Editor podržava:

- A4
- A3
- A2
- A1
- cijelu sliku
- slobodni izrez

Za A-formate dostupne su portrait i landscape orijentacije.

A-format nije ograničen granicama izvornog dokumenta. Ako dio odabranog formata izlazi izvan originalne slike ili stranice, taj dio izlaza ispunjava se bijelom pozadinom.

To omogućuje korištenje fizički definiranog formata čak i kada izvorni sken nema dovoljno piksela sa svih strana.

### Slobodni izrez

Slobodni izrez nema fiksni format ni aspect ratio. Crop se može:

- stvarati proizvoljne veličine
- pomicati
- mijenjati preko rubova i kutova
- proširiti izvan granica originala
- resetirati
- poništiti i vratiti pomoću Undo/Redo povijesti

Spremanje izreza je nedestruktivno: original ostaje otvoren i nepromijenjen, pa se iz iste stranice mogu spremiti npr. lijevi dio, desni dio i dodatni listić kao tri zasebne datoteke.

### Zoom i pan

Prikaz podržava zoom i pomicanje sadržaja. Dostupni su i `Prilagodi prikazu` te prikaz na `100 %`.

Kod PDF-a se pri zoomiranju sadržaj ponovno renderira preko PDFiuma, umjesto da se samo povećava ranije napravljena mala preview slika. To daje čišći prikaz teksta, linija i vektorskog sadržaja.

Za velike TIFF datoteke editor koristi tile/strip pristup kako bi se učitavalo samo potrebno područje, umjesto da se svaki put radi s jednom velikom preview bitmapom.

## Vodeni žig

Vodeni žig je zasebna, opcionalna funkcionalnost editora.

Moguće je:

- podesiti opacity
- podesiti veličinu
- klikom postaviti poziciju unutar izreza
- ukloniti vodeni žig prije spremanja

Prečaci:

- `F2` — postavi vodeni žig
- `F3` — ukloni vodeni žig

Slika vodenog žiga ugrađena je u aplikaciju kao `Assets/watermark.png`.

## Spremanje i profili kvalitete

Editor može spremiti izrez kao:

- PDF
- TIFF / TIF
- PNG
- JPG / JPEG

Dostupna su tri profila izvoza.

### Arhivski

Zadan za maksimalno očuvanje kvalitete:

- bez downsamplea
- TIFF koristi LZW kompresiju
- PNG je lossless
- PDF ugrađuje lossless PNG prikaz izreza
- JPEG quality 95

### Standardni

Namijenjen uobičajenom radu i manjoj veličini datoteke:

- maksimalno 300 DPI
- JPEG/PDF quality 90

### Kompaktni

Za manje izlazne datoteke:

- maksimalno 200 DPI
- JPEG/PDF quality 75

## Konvencija naziva pri ručnoj obradi

Editor može predložiti sufikse:

- `L`
- `R`
- `DODATAK`
- bez sufiksa

Kod višestraničnog PDF-a broj trenutne stranice stavlja se na početak naziva.

Primjer:

```text
Ulaz:
82 - MKR Donji Humac (1855-1905).pdf

12. stranica:
012_82 - MKR Donji Humac (1855-1905)_L.pdf
012_82 - MKR Donji Humac (1855-1905)_R.pdf
012_82 - MKR Donji Humac (1855-1905)_DODATAK.pdf
```

Ako je ulaz već jednostranična datoteka s logičkim brojem, npr.:

```text
003_821 - MKR Visoka-Split (1862-1870).pdf
```

predloženi rezultati zadržavaju taj broj:

```text
003_821 - MKR Visoka-Split (1862-1870)_L.pdf
003_821 - MKR Visoka-Split (1862-1870)_R.pdf
```

Save dialog ostaje slobodan: korisnik uvijek može promijeniti naziv, lokaciju i izlazni format.

## Tipičan korisnički tijek

Jedan od stvarnih workflowa za ručnu obradu nestandardne stranice izgleda ovako:

1. Otvori folder s jednostraničnim PDF-ovima ili slikama.
2. Pronađi problematičnu datoteku pomoću navigacije ili popisa foldera.
3. Odaberi `Slobodni izrez`.
4. Označi lijevu stranu dokumenta i spremi je sa sufiksom `L`.
5. Bez ponovnog otvaranja izvornika pomakni/promijeni crop na desnu stranu i spremi `R`.
6. Promijeni crop na dodatni listić i spremi `DODATAK`.
7. Prijeđi na sljedeću datoteku.

Drugi primjer je rad s velikom katastarskom kartom:

1. Otvori veliki TIFF.
2. Zoomiraj na željeno područje i pomakni prikaz.
3. Odaberi A1–A4 ili slobodni izrez.
4. Po potrebi postavi vodeni žig.
5. Spremi rezultat u arhivskom, standardnom ili kompaktnom profilu.

Treći primjer je priprema foldera digitaliziranih JPEG snimaka za daljnju obradu:

1. U glavnom prozoru klikni `JPEG u PDF`.
2. Odaberi ulazni folder ili ga povuci na prozor alata.
3. Provjeri automatski predloženu izlaznu putanju `PDF` unutar ulaznog foldera ili odaberi drugo odredište.
4. Klikni `Pretvori u PDF` i prati napredak obrade.
5. Provjeri završni izvještaj te po potrebi otvori kreirane jednostranične PDF-ove u editoru.

## Tehnologije

Projekt je napisan u C# i koristi:

- **.NET 10**
- **Windows Forms** za desktop UI
- **PDFsharp 6.2.4** za PDF manipulaciju, izvoz i JPEG u PDF konverziju
- **PDFiumCore 155.0.8057** za prikaz i ponovno renderiranje PDF stranica pri zoomu
- **BitMiracle.LibTiff.NET 2.4.660** za rad s velikim TIFF datotekama, tileovima i stripovima
- **SkiaSharp 4.152.1** za WebP prikaz
- **System.Drawing / GDI+** za standardne raster formate i grafičke operacije

Aplikacija se objavljuje kao self-contained Windows x64 single-file executable.

## Arhitektura

Kod je podijeljen na UI, modele i servise.

Neke od važnijih komponenti:

```text
MainForm
  ├─ brze operacije
  ├─ otvaranje editora
  └─ otvaranje JPEG u PDF alata

JpegToPdfForm
  ├─ odabir ulaznog i izlaznog foldera
  ├─ drag & drop foldera
  ├─ asinkrono pokretanje konverzije
  └─ napredak i prikaz rezultata

EditorForm
  ├─ navigacija kroz datoteke i stranice
  ├─ crop workflow
  ├─ export profili
  └─ vodeni žig

ImageEditorCanvas
  ├─ zoom / pan
  ├─ prikaz cropa
  ├─ resize crop handleovi
  └─ vizualni watermark

IEditorDocumentSource / IRasterImageSource
  ├─ PDF
  ├─ TIFF
  └─ raster slike

Services
  ├─ JpegToPdfService — pojedinačna i skupna konverzija JPEG u PDF
  ├─ PDF split / watermark
  ├─ crop export
  ├─ PDFium rendering
  ├─ TIFF region rendering
  └─ image processing
```

Ovakva podjela omogućuje da canvas i crop logika ne ovise direktno o tome dolazi li sadržaj iz PDF-a, TIFF-a ili obične slike. `JpegToPdfService` odvaja logiku konverzije od Windows Forms sučelja, dok `JpegToPdfForm` upravlja korisničkim unosom, napretkom i prikazom rezultata.

## Konkretni primjeri uporabe

- brzo staviti vodeni žig na cijeli PDF prije slanja korisniku
- izdvojiti jednu stranicu iz višestraničnog PDF-a i označiti je vodenim žigom
- podijeliti jednu široku PDF stranicu na lijevu i desnu polovicu
- pretvoriti folder sa stotinama JPEG snimaka u zasebne PDF-ove bez pojedinačnog otvaranja svake slike
- pregledavati folder od stotina jednostraničnih PDF-ova bez ručnog otvaranja svakog u zasebnom programu
- ručno izdvojiti više različitih područja iz jedne nestandardne skenirane stranice
- napraviti A3/A2/A1 izrez i kada dio formata izlazi izvan originalnog skena
- detaljno pregledavati veliku TIFF kartu i spremiti samo relevantno područje
- odabrati između arhivske kvalitete i manje distribucijske datoteke

## Ograničenja

- Aplikacija je namijenjena za **Windows x64**.
- Brza obrada na početnom ekranu podržava JPG/JPEG, PNG i PDF; širi skup formata dostupan je u editoru.
- Skupna JPEG u PDF konverzija obrađuje samo JPG/JPEG datoteke neposredno u odabranom folderu, bez rekurzivne obrade podfoldera.
- Konverzija stvara zaseban PDF za svaku sliku; ne spaja slike u višestranični PDF i ne radi OCR.
- Postojeći izlazni PDF preskače se prema nazivu, bez provjere njegova sadržaja. Datoteke poput `001.jpg` i `001.jpeg` imaju isto odredište `001.pdf`, pa se druga preskače.
- Skupna obrada nema mogućnost otkazivanja; zatvaranje prozora alata onemogućeno je dok obrada traje.
- PDF crop/export iz editora je trenutno **rasterizirani izlaz**. Tekst i vektori se kvalitetno ponovno renderiraju preko PDFiuma, ali spremljeni crop nije vektorski izrez izvornog PDF-a.
- PDF u editoru koristi radnu mrežu od 300 DPI za koordinatni sustav i fizičke crop dimenzije.
- Optimizirani TIFF renderer trenutno očekuje normaliziranu `TOPLEFT` orijentaciju.
- Vrlo veliki JPG/PNG/BMP/GIF dokumenti učitavaju se kao cijela raster slika i mogu koristiti više memorije od region-based PDF/TIFF prikaza.
- WebP trenutno koristi pretpostavljeni DPI od 300 kada format ne daje pouzdan DPI podatak.
- GIF se u editoru tretira kao pojedinačna slika, ne kao alat za uređivanje animacije.
- Originalne datoteke se ne prepisuju; rezultat se sprema kao nova datoteka.

<!-- ## Preuzimanje

Najnoviji objavljeni build nalazi se u GitHub sekciji **Releases**.

Preuzmi:

```text
DocumentTools.exe
```

Aplikacija je self-contained za Windows x64 i za pokretanje objavljene verzije nije potrebna zasebna instalacija .NET runtimea. -->

## Build iz izvornog koda

Za razvoj je potreban .NET 10 SDK.

```powershell
dotnet restore
dotnet build
```

Release single-file build:

```powershell
dotnet publish -c Release
```

<!-- Projekt sadrži i `publish-single-exe.bat` za jednostavniji publish na Windowsu. -->

## Zašto je projekt tehnički zanimljiv

Document Tools nije zamišljen kao generički demo editor, nego kao rješenje konkretnog radnog problema. Projekt demonstrira:

- pretvaranje stvarnog ponavljajućeg workflowa u desktop alat
- rad s više dokumenata i grafičkih formata kroz zajedničke apstrakcije
- nedestruktivnu obradu i zaštitu originalnih datoteka
- skupnu obradu datoteka uz odvojenu poslovnu logiku, asinkrono izvršavanje, izvještavanje o napretku i obradu pojedinačnih grešaka
- koordinatne transformacije za zoom, pan i crop
- Undo/Redo state za crop bez kopiranja velikih bitmapa
- region-based prikaz velikih TIFF i PDF dokumenata radi boljih performansi i kvalitete zooma
- korištenje managed i native biblioteka unutar jedne .NET aplikacije
- kontrolu trade-offa između kvalitete, DPI-ja i veličine izlazne datoteke
- self-contained deployment kao jedna Windows aplikacija

Za poslodavca projekt daje konkretniji signal od izoliranog tutorial projekta: pokazuje iterativno rješavanje stvarnog problema, rad s postojećim formatima i bibliotekama, optimizaciju nakon stvarnih performance problema te postupno razdvajanje UI-ja, modela i servisa kako aplikacija raste.

## Sigurnost izvornika

Aplikacija je projektirana tako da originalna datoteka ostane netaknuta. Crop, watermark i ostale transformacije spremaju se u novu izlaznu datoteku. Skupna JPEG u PDF konverzija dodatno štiti postojeće izlazne PDF-ove od prepisivanja.

---

Projekt se aktivno razvija prema stvarnim potrebama rada s digitaliziranim dokumentima i velikim skeniranim kartama.
