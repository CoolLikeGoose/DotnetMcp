OUT ?= C:/Code/Tools/DotnetMcpBuild

.PHONY: build test publish clean

build:
	dotnet build DotnetMcp.slnx

test:
	dotnet test DotnetMcp.slnx

publish:
	dotnet publish src/DotnetMcp -c Release -o "$(OUT)"

clean:
	dotnet clean DotnetMcp.slnx
