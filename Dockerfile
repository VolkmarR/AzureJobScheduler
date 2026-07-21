FROM mcr.microsoft.com/dotnet/sdk:10.0.302@sha256:ed034a8bf0b24ded0cbbac07e17825d8e9ebfe21e308191d0f7421eaf5ad4664 AS build
WORKDIR /src

COPY global.json Directory.Build.props .editorconfig ./
COPY src/AzureJobScheduler.Web/AzureJobScheduler.Web.csproj src/AzureJobScheduler.Web/
COPY src/AzureJobScheduler.Web/packages.lock.json src/AzureJobScheduler.Web/
RUN dotnet restore src/AzureJobScheduler.Web/AzureJobScheduler.Web.csproj --locked-mode

COPY src/AzureJobScheduler.Web/ src/AzureJobScheduler.Web/
RUN dotnet publish src/AzureJobScheduler.Web/AzureJobScheduler.Web.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.10@sha256:1fa23fc4872d95fd71c2833ebe65d7e84a43b2d51a31d119516852f13d9505a7 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "AzureJobScheduler.Web.dll"]
