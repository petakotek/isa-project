# Changelog

Přehled změn projektu podle historie Git, seřazený od nejnovějších. Změny jsou seskupeny podle data commitů.

## 2026-11-16

- Rozšířeno README o popis implementace, architektury, zpracování DNS zpráv a vyhledávání v lokálních zónách.
- Doplněny instrukce pro sestavení a spuštění, popis testování, očekávaný výstup testů, známé limitace a použité zdroje.
- Přidán záznam síťové komunikace `docs/doh.pcap` a jeho ukázka v README.
- Doplněny informace o použití AI v dokumentaci a komentářích testů.
- Dočasné soubory vytvářené v testech nahrazeny připravenými soubory ve složce `Fixtures`.
- Testy rozděleny do kategorií a provedeny drobné úpravy implementace.

## 2026-11-15

- Rozšířeny testy bloklistů, DNS zpráv, forwardingu, logování, spuštění serveru, TCP komunikace a časových limitů.
- Přidáno společné nastavení pro integrační testy využívající `dig` a odstraněny duplicitní testy.
- Přidána obsluha signálů `SIGINT` a `SIGTERM` a čekání na dokončení aktivních úloh při ukončování serveru.
- Upraveno předávání dotazů upstreamu tak, aby zachovávalo původní DNS zprávu včetně EDNS voleb a měnilo pouze ID na nulu.
- Sjednoceno logování výsledků dotazů a odstraněny duplicitní a pomocné výpisy na standardní výstup.
- Opraven číselný kód typu NS a počet záznamů v Additional sekci zkrácené UDP odpovědi bez OPT.
- Upraveno zpracování tabulátorů, komentářů a lokálních názvů v bloklistech.
- Přepracována struktura README.

## 2026-11-14

- Implementováno zpracování DNS dotazů přes TCP a přesunuty společné operace pro UDP a TCP do třídy `CommunicationTools`.
- Doplněna kontrola velikosti UDP odpovědí podle přítomnosti OPT a klientem oznámeného limitu, nejvýše 1232 bajtů; bez OPT se používá 512 bajtů.
- Přidáno zkracování příliš velkých UDP odpovědí s nastavením příznaku `TC`.
- Přidány integrační testy lokálních DNS odpovědí pomocí `dig`, testovací zóny a testy TCP komunikace.
- Opravena logika sestavování odpovědí pro CNAME a odstraněny duplicitní hodnoty v příslušné části kódu.
- Rozšířeno logování o názvy návratových kódů DNS a odstraněn pomocný výpis blokovaných domén.
- Upraven cíl `make clean`, aby odstraňoval výstupy sestavení aplikace i testů.

## 2026-11-09

- Založen soubor `CHANGELOG.md`.

## 2026-11-08

- Společná logika v UDP implementaci vyčleněna do pomocné metody.

## 2026-11-07

- Nápověda `-h` získala přednost před validací ostatních argumentů.
- Doplněna kontrola absolutní URL upstreamu a počtu hodnot argumentů.
- Parametr `-w` změněn na celé číslo s výchozí hodnotou 3 sekundy a zapojen do zpracování upstream požadavků.
- Přepracovány továrny na sockety a předávání vytvořených socketů jednotlivým instancím serveru.
- Typ parametru upstreamu změněn z řetězce na `Uri`.
- Upraveno ošetření výjimek a chyb při komunikaci s upstreamem.
- Vyčleněny pomocné metody pro výpis naslouchacích adres a nastavení odesílatele; odstraněny zbytečné asynchronní metody.
- Upraveno logování IPv4 adres při použití dual-stack socketu a označení dotazu typu ANY.

## 2026-11-06

- Parametr `-u` nastaven jako povinný.
- Upraveno vytváření a spouštění TCP a UDP socketů s předáním nastavení upstreamu a kontroly certifikátů.
- Doplněno zachycení chyby inicializace socketů s návratovým kódem 69.

## 2026-11-02

- Implementováno předávání DNS dotazů DoH upstreamu metodou HTTP POST s typem obsahu `application/dns-message`.
- Doplněno nulování ID předávaného dotazu a obnovení původního ID v odpovědi klientovi.
- Implementována kontrola TLS certifikátů, použití certifikátů z `SSL_CERT_FILE` a možnost vypnutí ověřování pomocí `--insecure`.
- Rozšířeno zpracování nepodporovaných typů v zónových souborech o jejich rozpoznání a upozornění.
- Rozšířeno README a upraven název projektu v dokumentaci.

## 2026-11-01

- Doplněno přidávání SOA do lokální odpovědi na dotaz na nepodporovaný typ.

## 2026-10-31

- Rozšířeno vyhledávání v lokálních zónách a sestavování DNS odpovědí.
- Přidána podpora lokálních dotazů typu ANY.
- Opravena logika zpracování CNAME a SOA záznamů.
- Upraveny datové typy a povinné vlastnosti struktur DNS záznamů.
- Struktura `ZoneFileArguments` přesunuta do společného souboru se záznamem `ZoneFileRowStruct`.
- Zjednodušena kontrola blokovaných domén a odstraněna nepotřebná rozhraní `IBlocker` a `IZoneRepository`.
- Odstraněn nadbytečný návrat z chybové větve při zpracování DNS zprávy.

## 2026-10-29

- Zpracování otázky DNS dotazu převedeno na třídu `QuestionRecord`.
- Typ záznamu v `ZoneFileRowStruct` změněn z řetězce na číslo.
- Upraven validátor zón pro práci se slovníkem typů DNS záznamů a IP adresami.
- Zpřesněny datové typy A a MX záznamů a doplněny komentáře datových struktur.

## 2026-10-26

- Přidány struktury `QueryRecord`, `HeaderRecord`, `QuestionRecord` a `ResourceRecordRecord` pro reprezentaci DNS zpráv.
- Implementována třída `Message` pro zpracování a validaci DNS dotazů.
- Přidána implementace UDP komunikace ve třídě `UdpSocketProduct`.

## 2026-10-25

- Implementováno načítání a zpracování zónových souborů ve třídách `ZoneRepository` a `ZoneValidator`.
- Přidáno rozhraní `IZoneData` a upraveny datové struktury zónových záznamů.
- Přidán repozitář blokovaných domén `BlockerRepository`.
- Přidána třída `Logger` a výčty `Verdicts` a `RCodes`.
- Zavedeny továrny na sockety a rozhraní `ISocketProduct`.
- Hlavní metoda upravena pro asynchronní běh a načítání více zónových souborů a bloklistů.
- Rozšířeno nastavení argumentů příkazové řádky o možnost označit parametr jako povinný.
- Odstraněny původní třída `Zone` a rozhraní `IZone`.

## 2026-10-07

- Přidán testovací projekt do řešení a vytvořeny první testy bloklistů.
- Přidány datové struktury a rozhraní pro zónové soubory a DNS záznamy.
- Upraveny metody pro registraci argumentů příkazové řádky, aby vracely vytvořené volby.
- Třída `Blocker` přesunuta do složky `Tools` a zjednodušeny její závislosti.

## 2026-10-01

- Doplněno rozpoznávání IPv4 adres při načítání bloklistů.
- Doplněno zpracování doménových jmen s koncovou tečkou v bloklistech.

## 2026-09-30

- Přidáno rozhraní a implementace třídy `Blocker` pro načítání a kontrolu blokovaných domén.
- Doplněno filtrování vybraných lokálních názvů při načítání bloklistů.
- Přidán cíl `make test`.

## 2026-09-23

- Přidáno rozhraní a implementace nástroje `CommandSetter` pro registraci argumentů příkazové řádky.
- Vytvořena vstupní třída `Program` a definovány parametry programu.
- Upraven projekt pro sestavení spustitelné aplikace v jednom souboru a aktualizován NuGet balíček pro příkazovou řádku.

## 2026-09-21

- Založen repozitář, řešení a projekt aplikace v C#.
- Přidány soubory README, licence a `.gitignore`.
- Přidán Makefile pro sestavení a úklid výstupů projektu.
- Přidána závislost na balíčku `System.CommandLine`.
