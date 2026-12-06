FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/NinerMonitor.csproj src/
RUN dotnet restore src/NinerMonitor.csproj

COPY src/ src/
RUN dotnet publish src/NinerMonitor.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish ./

EXPOSE 8080

USER $APP_UID
ENTRYPOINT ["dotnet", "NinerMonitor.dll"]
