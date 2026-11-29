FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY NhatDucSoftware.Core/NhatDucSoftware.Core.csproj NhatDucSoftware.Core/
COPY NhatDucSoftware.Web/NhatDucSoftware.Web.csproj NhatDucSoftware.Web/
RUN dotnet restore NhatDucSoftware.Web/NhatDucSoftware.Web.csproj

COPY NhatDucSoftware.Core/ NhatDucSoftware.Core/
COPY NhatDucSoftware.Web/ NhatDucSoftware.Web/
RUN dotnet publish NhatDucSoftware.Web/NhatDucSoftware.Web.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:8080
# Server time = Vietnam time. Code uses VietnamDate explicitly; this covers any stray DateTime.Now.
ENV TZ=Asia/Ho_Chi_Minh
# Disable appsettings FileSystemWatcher before CreateBuilder (avoids inotify limit on Render).
ENV DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "NhatDucSoftware.Web.dll"]
