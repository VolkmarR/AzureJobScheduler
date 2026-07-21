FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY src/AzureJobScheduler.Web/AzureJobScheduler.Web.csproj src/AzureJobScheduler.Web/
RUN dotnet restore src/AzureJobScheduler.Web/AzureJobScheduler.Web.csproj

COPY src/AzureJobScheduler.Web/ src/AzureJobScheduler.Web/
RUN dotnet publish src/AzureJobScheduler.Web/AzureJobScheduler.Web.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "AzureJobScheduler.Web.dll"]
