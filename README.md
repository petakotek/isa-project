# isa-dnsproxy

A filtering DNS-to-DNS-over-HTTPS (DoH) proxy written in C# for the ISA course project (2026). It loads local DNS zones and domain blocklists and forwards DNS queries to a DoH upstream using HTTP POST requests with the `application/dns-message` media type.

The project is under development. UDP implements query validation, filtering, local responses, and forwarding. TCP currently accepts connections and reads data, but does not yet answer DNS queries.

## Project structure

```text
Makefile                              Linux build and unit test targets
proxyProject/
  proxyProject.slnx                   .NET solution
  proxyProject/
    Program.cs                        Argument parsing, input loading, startup
    Socketer/                         Socket factories, UDP/TCP handling, DNS messages
    Tools/
      CommandSetter/                  System.CommandLine option setup
      Blocker/                        Blocklist parsing and repository
      Zone/                           Zone parsing, repository, and record models
    Enums/                            DNS response codes and processing verdicts
    Debug/                            Query logger
    Network/                          Separate server prototype, unused by Program
  proxyProject.Tests/                 xUnit tests for blocklist parsing
test/
  generate.py                         Startup stress test fixture generator
  measure.sh                          Startup timing and output checks
  fixtures/                           Stress test inputs
*.zone                                Sample local DNS zones
file.txt                              Sample domain blocklist
```

### Main structures

| Structure | Purpose |
| --- | --- |
| `SocketFactory`, `ISocketProduct` | Common creation and setup interface for UDP and TCP implementations. |
| `QueryRecord` | Parsed query, validation result, EDNS flag, and message sections. |
| `HeaderRecord`, `QuestionRecord` | DNS header and question fields, including raw question bytes for responses and forwarding. |
| `ResourceRecordRecord` | Resource record metadata and raw RDATA bytes. |
| `ZoneFileArguments` | Zone origin, default TTL, and records grouped by owner in a case-insensitive `ILookup<string, ZoneFileRowStruct>`. |
| `ZoneFileRowStruct`, `IZoneData` | Local record owner, TTL, type, and typed data for A/AAAA, NS, CNAME, MX, and SOA records. |
| `List<LinkedList<string>>` | Loaded blocklists, with one linked list of domains per file; matching scans entries sequentially. |

UDP queries are validated before blocklist and local-zone checks. Block matching is case-insensitive and includes subdomains. Local-zone selection uses the longest matching origin. Forwarding restores the original query ID in the upstream reply.

## Requirements and build

- .NET 10 SDK for building and unit tests.
- GNU Make for Makefile commands.
- Python 3 and Bash for the startup stress test.
- `dig` for manual DNS checks.
- Access to NuGet during the first build and to a DoH endpoint for forwarding.

Run commands from the repository root unless stated otherwise.

```sh
make
```

This publishes a self-contained, single-file **Linux x64** executable named `isa-dnsproxy` in the repository root. The published executable does not require a separately installed .NET runtime.

For a development build:

```sh
dotnet build ./proxyProject/proxyProject/proxyProject.csproj
```

## Running

Start on loopback port 5300 using the supplied zone and blocklist:

```sh
./isa-dnsproxy -u https://dns.google/dns-query \
  -a 127.0.0.1 -p 5300 -z home.lan.zone -b file.txt
```

Alternatively, run from source:

```sh
dotnet run --project ./proxyProject/proxyProject/proxyProject.csproj -- \
  -u https://dns.google/dns-query -a 127.0.0.1 -p 5300 \
  -z home.lan.zone -b file.txt
```

Stop with `Ctrl+C`. Port 5300 avoids the privileges normally required to bind port 53 on Linux. Without `-a`, the proxy uses IPv6 dual-stack sockets to accept IPv4 and IPv6 traffic.

| Option | Meaning |
| --- | --- |
| `-u URL` | Upstream DoH URL; required. |
| `-p PORT` | UDP and TCP listening port; defaults to `53`. |
| `-a ADDRESS` | Literal IPv4 or IPv6 bind address; defaults to all interfaces. |
| `-z FILE...` | One or more local zone files; required. |
| `-b FILE...` | Optional blocklist files. |
| `-w SECONDS` | Parsed timeout option; currently not applied to the HTTP client. |
| `--insecure` | Disable TLS certificate and hostname verification for UDP DoH forwarding. |

Multiple files can follow `-z` or `-b`. The startup script also uses repeated `-z` and `-b` options. Duplicate file paths are removed before loading.

For UDP DoH connections, `SSL_CERT_FILE` can point to a PEM certificate bundle used as a custom root trust store. Listening addresses are printed to standard error; query logs and development diagnostics are printed to standard output.

## Input files

Zones use a subset of the DNS master-file format. The parser recognizes `$ORIGIN`, numeric `$TTL`, `@`, semicolon comments, and A, AAAA, NS, CNAME, MX, and SOA records. Keep SOA records on a single line:

```dns
$ORIGIN example.lan.
$TTL 3600
@ IN SOA ns.example.lan. admin.example.lan. 1 3600 600 86400 300
@ IN NS ns.example.lan.
ns IN A 192.0.2.53
www IN A 192.0.2.10
www IN AAAA 2001:db8::10
alias IN CNAME www.example.lan.
@ IN MX 10 mail.example.lan.
mail IN A 192.0.2.25
```

Blocklists accept domain names and hosts-style entries separated by spaces. IP addresses and selected local hostnames are skipped, and trailing dots are removed. Use a standalone `#` token to begin a comment:

```text
# advertising
ads.example.com
0.0.0.0 tracker.example.net telemetry.example.net.
```

Sample zones include `home.lan.zone`, `sub.home.lan.zone`, `nesfit.lan.zone`, and `other.lan.zone`.

## Testing

### Unit tests

```sh
dotnet test ./proxyProject/proxyProject.Tests
```

The xUnit tests cover blocklist entries, hosts-style input, IP address handling, and trailing-dot normalization. They do not provide end-to-end DNS coverage.

The root Makefile also provides a `test` target. Use `make -B test` to force it to run: plain `make test` can treat the existing `test/` directory as an up-to-date target because this target is not declared phony.

### Manual UDP checks

With the proxy running using the command above, run these in another terminal:

```sh
# Local records from home.lan.zone
dig @127.0.0.1 -p 5300 www.home.lan A
dig @127.0.0.1 -p 5300 www.home.lan AAAA

# Blocked domain and its subdomain from file.txt
dig @127.0.0.1 -p 5300 ads.example.com A
dig @127.0.0.1 -p 5300 child.ads.example.com A

# External query through the DoH upstream
dig @127.0.0.1 -p 5300 example.org A
```

The local zone contains `192.0.2.10`, `192.0.2.11`, and `2001:db8::10` for `www.home.lan`. Blocklist responses use `NXDOMAIN`. See the limitations below when interpreting results. TCP queries with `dig +tcp` are not supported yet.

### Startup stress test

```sh
make -C test generate
make -C test test
```

The generator writes 20 zone files containing 50,030 records and 20 blocklists containing 200,000 domain entries. The test launches `../isa-dnsproxy`, waits for four listening lines (IPv4 and IPv6 for both UDP and TCP), and stops the process. It requires readiness within five seconds, empty standard output, no duplicate listening lines, and a running process at readiness. It checks startup only; it does not send DNS queries or require a working upstream.

Override the binary or port when needed; the binary path is relative to `test/`:

```sh
make -C test test BINARY=../isa-dnsproxy PORT=5400
```

The current source prints blocklists during startup, so it does not meet this test's empty-standard-output requirement.

## Current limitations

- TCP DNS framing, response generation, and forwarding are unfinished.
- The UDP receive loop continues to forward after blocklist and local-zone checks, even when those checks have already sent a response. A query can receive multiple replies or contact the upstream unnecessarily.
- `-w` is read but does not configure the upstream timeout.
- Argument parsing does not yet handle parse errors or invoke the built-in help action before startup.
- Zone parsing and blocklist validation implement only part of the intended input validation; full DNS master-file compatibility is not provided.

## License

MIT; see [LICENSE](LICENSE).
