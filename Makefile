.PHONY: all clean NixDevShellName

PROJECT = ./proxyProject/proxyProject/proxyProject.csproj
EXECUTABLE = isa-dnsproxy

all:
	dotnet publish $(PROJECT) -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o .
	chmod +x ./$(EXECUTABLE)

test:
	dotnet test ./proxyProject/proxyProject.Tests

clean:
	rm -rf ./bin ./obj ./$(EXECUTABLE) isa-dnsproxy isa-dnsproxy.pdb

NixDevShellName:
	@echo "csharp"
