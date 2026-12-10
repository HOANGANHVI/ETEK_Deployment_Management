FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/ETEK.DeploymentManagement.Worker/ETEK.DeploymentManagement.Worker.csproj
RUN dotnet publish src/ETEK.DeploymentManagement.Worker/ETEK.DeploymentManagement.Worker.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ETEK.DeploymentManagement.Worker.dll"]
