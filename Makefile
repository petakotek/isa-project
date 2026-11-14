.PHONY: all clean NixDevShellName

PROJECT = ./proxyProject/proxyProject/proxyProject.csproj
EXECUTABLE = isa-dnsproxy

all:
	dotnet publish $(PROJECT) -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o .
	chmod +x ./$(EXECUTABLE)

test:
	dotnet test ./proxyProject/proxyProject.Tests

clean:
	rm -rf ./proxyProject/proxyProject/bin ./proxyProject/proxyProject/obj ./$(EXECUTABLE) isa-dnsproxy isa-dnsproxy.pdb ./proxyProject/proxyProject.Tests/bin ./proxyProject/proxyProject.Tests/obj

NixDevShellName:
	@echo "csharp"
