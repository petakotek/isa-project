TBD

# ISA Project - Filtering DNS-to-DoH Proxy

## Obecné informace k projektu
Konzolová aplikace, která implementuje DNS proxy, která přijímá Do53 dotazy a přeposílá je DoH rekurzivnímu resolveru. Zároveň implementuje možnost
použítí lokálních zone souborů, které program používá pro lokální zjištění odpovědi. Implementuje také načítání souborů, které v sobě
obsahují blokované domény a ty nepřeposílá dále, kdy informuje klienta o tomto stavu.

## Instrukce pro sestavení a spuštění

## Implementované řešení a jeho chování

### Architektura daného řešení

### Použité knihovny

### Použitý veřejný DoH resolver

### Jak jsou DNS zprávy zpracovávány a sestavovány

### Jak jsou zónové soubory uloženy a následně v nich vyhledáváno

### Výňatek z programu tshark zachycující dotaz jednoho klienta

```
./isa-dnsproxy -p 5300 -a 127.0.0.1 -u https://cloudflare-dns.com/dns-query

dig @127.0.0.1 -p 5300 fit.vutbr.cz


2026-11-15 14:18:44.493158 loopback0 Out IP (tos 0x0, ttl 64, id 482, offset 0, flags [none], proto UDP (17), length 81)
    127.0.0.1.42081 > 127.0.0.1.5300: 19390+ [1au] A? fit.vutbr.cz. ar: . OPT UDPsize=1232 [COOKIE 00fc9e37c6c3519f] (53)
2026-11-15 14:18:44.493561 loopback0 In  IP (tos 0x0, ttl 64, id 482, offset 0, flags [none], proto UDP (17), length 81)
    127.0.0.1.42081 > 127.0.0.1.5300: 19390+ [1au] A? fit.vutbr.cz. ar: . OPT UDPsize=1232 [COOKIE 00fc9e37c6c3519f] (53)
2026-11-15 14:18:44.701049 loopback0 Out IP (tos 0x0, ttl 64, id 4168, offset 0, flags [DF], proto UDP (17), length 91)
    127.0.0.1.5300 > 127.0.0.1.42081: 19390$ q: A? fit.vutbr.cz. 1/0/1 fit.vutbr.cz. [4h] A 147.229.9.23 ar: . OPT UDPsize=1232 [Opt15 0012] (63)
2026-11-15 14:18:44.701524 loopback0 In  IP (tos 0x0, ttl 64, id 4168, offset 0, flags [DF], proto UDP (17), length 91)
    127.0.0.1.5300 > 127.0.0.1.42081: 19390$ q: A? fit.vutbr.cz. 1/0/1 fit.vutbr.cz. [4h] A 147.229.9.23 ar: . OPT UDPsize=1232 [Opt15 0012] (63)
```

## Testování 
the testing section described in Testing;
You MUST provide your own automated tests, run by make test, using the language's native testing framework where one exists. They SHOULD cover all functionality required by the assignment, normal behavior and edge cases alike. Tests created with AI assistance MUST be marked (AI-USAGE.md).
The testing section of README.md MUST make the tests reproducible: what was tested, why, how, in which environment (topology, software versions, the dev-envs commit), and with which inputs, expected outputs, and actual outputs. Raw inputs and outputs alone are not enough. Textual output SHOULD be preferred over screenshots. If a comparable tool exists, a brief comparison SHOULD be included.

## Známé limitace řešení
Nejsou známé limitace řešení.

## Použití AI při projektu
- Výpomoc s vysvětlením programování síťových věcí a paralelních procesů v C#
- Výpomoc s vysvětlením a použítím Cancellation tokenů v C#
- Výpomoc s testováním projektu a vytváření pomocných metod pro testování
- Opravy překlepů
- Výpomoc s nastavováním kontroly certifikátů za pomocí C#
- Generace typů dotazů do slovníku v Logger.cs

## Použité zdroje
TBD
- MOCKAPETRIS, Paul. RFC 1035: Domain Names - Implementation and Specification, 1987. https://www.rfc-editor.org/rfc/rfc1035
- HOFFMAN, Paul and McMANUS, Patrick. RFC 8484: DNS Queries over HTTPS (DoH), 2018. https://www.rfc-editor.org/rfc/rfc8484

