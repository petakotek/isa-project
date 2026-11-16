# ISA Project - Filtering DNS-to-DoH Proxy

## Obecné informace k projektu
Konzolová aplikace, která implementuje DNS proxy, která přijímá Do53 dotazy a přeposílá je DoH rekurzivnímu resolveru. Zároveň implementuje možnost
použítí lokálních zone souborů, které program používá pro lokální zjištění odpovědi. Implementuje také načítání souborů, které v sobě
obsahují blokované domény a ty nepřeposílá dále, kdy informuje klienta o tomto stavu. Projekt vychází ze [zadání](https://git.fit.vutbr.cz/NESFIT/ISA-Project).

## Instrukce pro sestavení a spuštění
Pro sestavení projektu je nejprve nutné mít nainstalovaný .NET 10.
### Instalace SDK
.NET SDK dovoluje vývoj aplikací s .NET. Pokud nainstalujete SDK, nemusíte instalovat prostředí pro běh programu
``` shell
sudo apt-get update && \
sudo apt-get install -y dotnet-sdk-10.0
```
```
### Překlad
vstupte do kořenové složky, kde bude i toho README.md. Následně za pomocí Makefile program přeložte
`make` 
Dojde k překladu aplikace.
### Spuštění serveru
Server je potom možné spustit:
``` shell
./isa-dnsproxy -u DOH_URL [-p PORT] [-a ADDRESS] [-z ZONEFILE]... [-b BLOCKLIST]... [-w TIMEOUT] [--insecure]
./isa-dnsproxy -h | --help
```
Kde následující příznaky mají tento význam:
- `-u DOH_URL`: DOH_URL je adresa externího DNS serveru, ten je volán pokud odpověď na zprávu nepatří do lokální zóny. Proxy odpovídá lokálně i při neexistujícím jménu (NXDOMAIN + SOA) nebo chybějícím typu (NOERROR, prázdná Answer sekce a SOA).
- `-p PORT`: PORT je port, na kterém má být server spuštěn, defaultní hodnota je `53`.
- `-a ADDRESS`: ADDRESS je lokální adresa, na kterém server poběží. Jedná se o IPv4 nebo IPv6 adresu. Pokud adresa není
vyplněna, tak se použijí `všechny lokální adresy`
- `-z ZONEFILE`: ZONEFILE je cesta k zone souboru, který bude načten, může jich být více.
- `-b BLOCKLIST`: BLOCKLIST je ceseta k souboru blokovaných domén, který bude načten. Může jich být více.
- `-w TIMEOUT`: TIMEOUT je časový údaj v celých sekundách, který říká, kolik času má upstream na to, aby odpověděl. Defaultní
hodnota je `3s`
- `--insecure`: značka říká, zda má být zrušena verifikace TLS certifikátů.

## Implementované řešení a jeho chování
Tato sekce popisuje implementaci řešení a jeho chování.
Server zpracovává DNS dotazy pomocí lokálních zónových souborů, bloklistů nebo předáním upstream DoH resolveru.
Svou činnost zaznamenává prostřednictvím třídy Logger. Implementace využívá pomocné datové struktury a metody rozdělené podle jejich odpovědností,
což umožňuje jejich opakované použití.

### Architektura daného řešení
Projekt je rozdělen do dvou samostatných projektů, kdy projekt proxyProject je implementací serveru a proxyProject.Tests implementací
testů nad serverem.

Program začíná v souboru Program.cs, kde probíhá registrace dostupných příznaků. Následně je jsou volány repozitáře pro
blokované soubory (`BlockerRepository`) a zone soubory (`ZoneRepository`), které implementují logiku zpracování těchto souborů a jejich kontrolu.
Dojde k vytvoření továrních metod pro TCP a UDP komunikaci, tyto metody následně vrací instanci produktu, který vytváří pro
sebe schránku (socket) a nastavuje si ji. Následně si každý produkt volá metodu `StartReceive`, která začíná odposlech serveru
pro daný transportní protokol. Z této metody je následně vše řízeno.

Souběžnost je docílena pomocí asynchroního I/O a úloh Task. - UDP a TCP běží souběžně. V Program.cs spouštíš obě přijímací smyčky a pomocí Task.WhenAll čeká na jejich dokončení.
UDP a TCP jsou zároveň zpracovávány souběžně, nad každým UDP datagramem je spuštěn `ParseClientRequestAsync`, nečeká se na dokončení
úlohy a je tedy možné příjmout dalšího klienta. Pro TCP to funguje podobně, zde je nejprve ustaveno spojení s klientem  a následně volána metoda
`HandleClientAsync` a následně je pokračováno v příjímaní dalších klientů.

### Použité knihovny
Používány systémové knihovny + NuGet balíček [System.CommandLine](https://www.nuget.org/packages/System.CommandLine)
### Použitý veřejný DoH resolver
Použitý veřejný Doh resolver byl od společnosti Google (https://dns.google/dns-query). Dokumentace [[1](#google-llc-dns-over-https-doh-online-google-developers-2024-09-03-dostupné-z-httpsdevelopersgooglecomspeedpublic-dnsdocsdoh)] popisuje, že tento server dva endpointy, kdy jeden z nich
přímo výchází z RFC 8484 [[2](#hoffman-paul-and-mcmanus-patrick-rfc-8484-dns-queries-over-https-doh-2018-httpswwwrfc-editororgrfcrfc8484)].
To znamená, že server například musí implementovat GET a POST metody, pokud použiji metodu POST, tak DNS dotaz je součástí těla HTTP dotazu
a jeho Content-Type hlavička dotazu odpovídá typu zprávy, v tomto případě `application/dns-message`.

### Jak jsou DNS zprávy zpracovávány a sestavovány
**Zpracování DNS zpráv**

DNS zprávy jsou zpracovávány v metodě `Message.CheckMessage()`, která provádí všechny kroky validace, které jsou popsány v 
zadání projektu. V této metodě je zároveň vytvořena struktura `QueryRecord`, ve které je uložen cvelá dotaz pro pozdější práci, 
jsou v ní další struktury reprezentující všechny sekce DNS dozazu a pomocné datové proměnné pro uložení originálního dotazu
(`HeaderRecord, QuestionRecord, AnswerRecords, AuthorityRecords, AdditionalRecords`).

**Sestavování DNS zpráv**

V případě, že zadaný dotaz není blokován, ani v zone souboru. Je celý dotaz, který je uložen QueryRecord.OriginalData poslán na
upstream bez původního Header ID. Následně jak je odpoveď obdržena, tak originální Header ID je zde vložen a odpoveď poslána klientovi.

V případě, že je během zpracovávání dotazu nalezena nějaká chyba, tak je volána metoda `ParseResponse`, která na základě chyby (NOTIMP, REFUSED, FORMERR). Vygeneruje
chybovou odpoveď klientovi metodou `GenerateErrorResponse`, zde je na základě RCODE sestavena odpoveď a poslána klientovi.

V případě, že odpoveď je nalezena blokována. Je volána metoda `CheckBlockedDomains` uvnitř které je volána metoda stejně jako 
v případě chyby a to `GenerateErrorResponse` a odesláno `NXDOMAIN` klientovi.

Pokud se však dotaz nachází v zone souboru za pomocí metody `CheckLoadedZones`, je volána metoda `GenerateLocalResponse`,
která orchestruje vytváření lokální odpovědi, sestaví hlavičku za pomocí metody `BuildHeaderAndFlags` a určuje také jestli je 
potřeba přidat SOA zaznám do odpovědi, například pokud daný typ neexistuje, ale ORIGIN odpovídá. Kontroluje také, jestli dotaz nenese
OPT a podle toho jej generuje. Sestavuje všechny odpovědi a další RR zaznámy. Volá pomocné metody pro sestavení odpovědi pro CNAME,
pokud je potřeba `GetCNameAnswers` v opačném případě pro běžné odpovědi `GenerateRRecords`. Následně je vytvořena celá odpověď a vrácena hlavní metodě,
`ParseClientRequestAsync` pro UDP a TCP. Ve všech těchto metodách, ze zaroveň pracuje s pomocnými strukturami, ze kterých se 
získávají data.
### Jak jsou zónové soubory uloženy a následně v nich vyhledáváno
Jednotlivé soubory jsou uloženy jako struktury `ZoneFileArguments`, kdy každá tato struktura obsahuje rozhraní ILookup,
které v sobě obsahuje název daného záznamu na řádku a strukturu `ZoneFileRowStruct`, ve kterém jsou uloženy všechna data daného řádku,
tedy například owner, ttl apod. V této struktuře je zároveň rozhraní `IZoneData`, které využívá principu LSP (Liskov Substitution Principle). Tohoto vzoru jsem využil,
jelikož jsem nepřišel na žádné jiné, pro mě, rozumné řešení.

V zónových souborech je následně vyhledáváno za pomocí LINQ. Hledání souboru, ve kterém se nachází daný záznam je v metodě
`CheckLoadedZones`, kde za pomocí metody LINQ Where je nalezena struktura, kde její ORIGIN odpovídá dotazu nebo aspoň jeho část.
Následně za pomocí `OrderByDescending` jsou seřazeny sestupně a vybrán ten první (nejdelší apex podle zadání vyhrává).
Volání metody `GenerateLocalResponse` ochestruje sestavování odpovědi.

Pokud daný zaznam obsahuje CNAME a nebyl na něj dotaz, přechází se do metody `GetCNameAnswers`. V metodě je prvně pokus o nalezení
daného dotazovaného typu (pokud jich je víc se stejným typem, jsou generovány odpovědi pro všechny tyto záznamy).
Následně je přečten CNAME zaznam, generována odpověď CNAME a přečtena jeho hodnota, s touto hodnotou je následně hledáno dál dokud
se zaznam nenajde, dojde počet hopů (je jich 8), nebo dojde ke smyčce. Smyčka je kontrolována v pomocném struktuře `HashSet<string> visitedNames`.

Implementovaná je funkcionalita pouze nad typy zmíněné v zadání. V případě dotazu na nepodporující typ je vypsán SOA záznam. Pokud je při
zpracovávání zone souboru zjištěno, že má v sobě nepodporovaný typ, je vypsáno upozornění s konkrétním názvem a jakého řádku se týká.
### Výňatek z programu tcpdump zachycující dotaz jednoho klienta

```
./isa-dnsproxy -p 5300 -a 127.0.0.1 -u -u https://dns.google/dns-query

dig @127.0.0.1 -p 5300 fit.vutbr.cz


2026-11-16 08:20:59.059993 loopback0 In  IP (tos 0x0, ttl 64, id 43714, offset 0, flags [none], proto UDP (17), length 81)
    127.0.0.1.45118 > 127.0.0.1.5300: [udp sum ok] UDP, length 53
2026-11-16 08:20:59.187382 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 40) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [S], cksum 0xaa15 (incorrect -> 0xd01b), seq 1456034008, win 64660, options [mss 1220,sackOK,TS val 1916799400 ecr 0,nop,wscale 10], length 0
2026-11-16 08:20:59.214631 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 40) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [S.], cksum 0x87f2 (correct), seq 2632222400, ack 1456034009, win 65535, options [mss 1410,sackOK,TS val 4270268868 ecr 1916799400,nop,wscale 8], length 0
2026-11-16 08:20:59.214718 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 32) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [.], cksum 0xaa0d (incorrect -> 0xb632), seq 1, ack 1, win 64, options [nop,nop,TS val 1916799427 ecr 4270268868], length 0
2026-11-16 08:20:59.242142 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 1544) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [P.], cksum 0xaff5 (incorrect -> 0x3852), seq 1:1513, ack 1, win 64, options [nop,nop,TS val 1916799454 ecr 4270268868], length 1512
2026-11-16 08:20:59.268660 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 32) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [.], cksum 0xac1f (correct), seq 1, ack 1513, win 1049, options [nop,nop,TS val 4270268923 ecr 1916799454], length 0
2026-11-16 08:20:59.284035 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 3656) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [P.], cksum 0xb835 (incorrect -> 0xa6ad), seq 1:3625, ack 1513, win 1049, options [nop,nop,TS val 4270268938 ecr 1916799454], length 3624
2026-11-16 08:20:59.284036 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 425) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [P.], cksum 0xf634 (correct), seq 3625:4018, ack 1513, win 1049, options [nop,nop,TS val 4270268938 ecr 1916799454], length 393
2026-11-16 08:20:59.284102 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 32) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [.], cksum 0xaa0d (incorrect -> 0xa191), seq 1513, ack 3625, win 70, options [nop,nop,TS val 1916799496 ecr 4270268938], length 0
2026-11-16 08:20:59.284114 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 32) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [.], cksum 0xaa0d (incorrect -> 0xa005), seq 1513, ack 4018, win 73, options [nop,nop,TS val 1916799496 ecr 4270268938], length 0
2026-11-16 08:20:59.291599 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 112) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [P.], cksum 0xaa5d (incorrect -> 0x651f), seq 1513:1593, ack 4018, win 73, options [nop,nop,TS val 1916799504 ecr 4270268938], length 80
2026-11-16 08:20:59.331863 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 32) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [.], cksum 0x9bb5 (correct), seq 4018, ack 1593, win 1049, options [nop,nop,TS val 4270268978 ecr 1916799504], length 0
2026-11-16 08:20:59.360071 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 245) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [P.], cksum 0xaae2 (incorrect -> 0x27d4), seq 1593:1806, ack 4018, win 73, options [nop,nop,TS val 1916799572 ecr 4270268978], length 213
2026-11-16 08:20:59.393274 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 32) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [.], cksum 0x9a56 (correct), seq 4018, ack 1806, win 1049, options [nop,nop,TS val 4270269048 ecr 1916799572], length 0
2026-11-16 08:20:59.428685 eth3  In  IP6 (flowlabel 0x4cfd8, hlim 121, next-header TCP (6) payload length: 1123) 2001:4860:4860::8888.443 > 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304: Flags [P.], cksum 0x3d97 (correct), seq 4018:5109, ack 1806, win 1049, options [nop,nop,TS val 4270269080 ecr 1916799572], length 1091
2026-11-16 08:20:59.451747 loopback0 In  IP (tos 0x0, ttl 64, id 13795, offset 0, flags [DF], proto UDP (17), length 85) 127.0.0.1.5300 > 127.0.0.1.45118: [udp sum ok] UDP, length 57
2026-11-16 08:20:59.476311 eth3  Out IP6 (flowlabel 0x6e91b, hlim 64, next-header TCP (6) payload length: 32) 2a00:11b1:10c0:f791:c1a2:3a1:ed1f:7a36.44304 > 2001:4860:4860::8888.443: Flags [.], cksum 0xaa0d (incorrect -> 0x994c), seq 1806, ack 5109, win 75, options [nop,nop,TS val 1916799689 ecr 4270269080], length 0
```
Celý soubor doh.pcap je k dizopici je složce [docs/doh.pcap](/docs)

## Testování 
Testy jsou rozděleny do kategorií, které pokrývají.
### Co bylo testováno
- **Testy týkající se logování**
  - `proxyProject.Tests/LoggerTests`

- **Testy práce s blokovanými soubory a jejich fungování**
    - `proxyProject.Tests/BlockerTests.cs`

- **Testy testující zpracování dotazů za pomocí `dig`**
  - `proxyProject.Tests/DigTests.cs`

- **Testy na forwarding, které vytváří lokální testovací server, který posílá odpovědi**
  - `proxyProject.Tests/ForwardingTests.cs`

- **Testy na zpracování zpráv**
  - `proxyProject.Tests/MessageTests.cs`

- **Testy pokrývající případy spuštění serveru**
  - `proxyProject.Tests/StartupTests.cs`

- **Testy pokryvacící TCP komunikaci se serverem**
  - `proxyProject.Tests/DigTests.cs`
  - `proxyProject.Tests/TcpTests.cs`

- **Testy pokryvacící UDP komunikaci se serverem**
  - `proxyProject.Tests/DigTests.cs`

- **Testy časovače**
  - `proxyProject.Tests/TimingTests.cs`

### Proč to bylo testováno
Testy pokrývají zadání, kde byla implicitně popsána daná implementace, která musí být. Zároveň bylo potřeba zjistit případné nesrovnalosti
se zadáním a opravit chyby, které při testování byly objeveny.
### Jak to bylo testováno
- Testy týkající se lokálních zone a block souborů byly testovány nad vytvořenými soubory ve složce `Fixures/`, následně byly 
porovnávány očekávané výstupy se skutečnými
- Testování zpráv probíhalo za pomocí vytvoření testovacího serveru, na něj jsou následně posílány zprávy.
Ověřuje se aktuální výstup a logování.
- Startup testy testují spouštění serveru, to znamená, že je vypsána úvodní zpráva pro `listening on`, schránky poslouchají na portu,
na kterém mají a že například dotaz využívající IPv6 není obsloužen, pokud 
- Forwarding testy testují chování serveru nad uměle vytvořeným upstreamem, tedy že je například vynulována hlavička dotazu, 
příznaky nejsou modifikovány apod.
- TCP a UDP testují situace, kdy může dojít k chybě. U UDP je testováno správné zaříznutí zprávy v případě, že odpověď je příliš velká
a je nastaven `TC` příznak [[4](#damas-joao-graff-michael-and-vixie-paul-rfc-6891-extension-mechanisms-for-dns-edns0-2013-httpswwwrfc-editororginforfc6891section-7)]. U TCP například, že proxy musí zpracovat několik po sobě jdoucích dotazů na jedno připojení, nebo že má dvoubytový prefix,
který odpovídá délce [[3](#mockapetris-paul-rfc-1035-domain-names---implementation-and-specification-1987-httpswwwrfc-editororgrfcrfc1035)] [[5](#dickinson-john-et-al-rfc-7766-dns-transport-over-tcp---implementation-requirements-2016-httpswwwrfc-editororginforfc7766section-8)].
Testováno to bylo tak, že byly odesílány kusy dotazu a následně porovnáváno chování, u UDP byla vytvořena uměle delší odpověď.
- Testy na logování testovaly situace, kdy je potřeba vypsat různý výstup, tedy například pokud server obdrží SIGTERM. Testováno
to bylo tak, že byly porovnávány výstupy s očekávanými.
### Prostředí pro testy
Veškerý vývoj a testování probíhal v testovacím prostředí přidělené vyučujícími využívající Nix. Toto je důležitá informace,
protože jinak nemusí projekt a testy fungovat správně. Projekt není určen pro Windows prostředí, ani Mac OS.

Stažení lokálního prostředí:
```shell
git clone https://git.fit.vutbr.cz/NESFIT/dev-envs.git
```

Aktivace lokálního prostředí
```shell
nix develop dev-envs#isa -c nix develop dev-envs#csharp
```

### Očekávaná odpověď z testů
Testy je možné spustit příkazem v kořenovém adresáři projektu (tam, kde je toto README) příkazem
```shell
make test
```
Očekávaný podobný výstup je tento:
```shell
root@localnb:~/isa-project$ make test

dotnet test ./proxyProject/proxyProject.Tests
  Determining projects to restore...
  All projects are up-to-date for restore.
  proxyProject -> /ProxyProject/isa-project/proxyProject/proxyProject/bin/Debug/net10.0/isa-dnsproxy.dll
  proxyProject.Tests -> /ProxyProject/isa-project/proxyProject/proxyProject.Tests/bin/Debug/net10.0/proxyProject.Tests.dll
Test run for /ProxyProject/isa-project/proxyProject/proxyProject.Tests/bin/Debug/net10.0/proxyProject.Tests.dll (.NETCoreApp,Version=v10.0)
VSTest version 18.0.2 (x64)

Starting test execution, please wait...
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:   133, Skipped:     0, Total:   133, Duration: 21 s - proxyProject.Tests.dll (net10.0)
```

## Známé limitace řešení
Implementovaná je funkcionalita pouze nad typy zmíněné v zadání. Omezení na A, AAAA, NS, MX, CNAME a SOA se týká lokálních zón. Ostatní typy mimo lokální zóny se mohou předávat upstreamu.

## Použití AI při projektu
- Výpomoc s vysvětlením programování síťových věcí a paralelních procesů v C#
- Výpomoc s vysvětlením a použítím Cancellation tokenů v C#
- Výpomoc s testováním projektu a vytváření pomocných metod pro testování
- Opravy překlepů
- Výpomoc s vysvětlováním a nastavováním kontroly certifikátů za pomocí C#
- Generace typů dotazů do slovníku v Logger.cs
- Výpomoc při zápisu bitových operací

## Použité zdroje

##### HOFFMAN, Paul and McMANUS, Patrick. RFC 8484: DNS Queries over HTTPS (DoH), 2018. https://www.rfc-editor.org/rfc/rfc8484

##### GOOGLE LLC. DNS-over-HTTPS (DoH). Online. Google Developers. 2024-09-03. Dostupné z: https://developers.google.com/speed/public-dns/docs/doh/

##### MOCKAPETRIS, Paul. RFC 1035: Domain Names - Implementation and Specification, 1987. https://www.rfc-editor.org/rfc/rfc1035

##### DAMAS, Joao, GRAFF, Michael and VIXIE, Paul. RFC 6891: Extension Mechanisms for DNS (EDNS(0)), 2013. https://www.rfc-editor.org/info/rfc6891/#section-7

##### DICKINSON, John et al. RFC 7766: DNS Transport over TCP - Implementation Requirements, 2016.  https://www.rfc-editor.org/info/rfc7766/#section-8