FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src
COPY Directory.*.props global.json ./
COPY backend/src backend/src
RUN dotnet restore backend/src/Host/RY.Api --locked-mode && dotnet publish backend/src/Host/RY.Api --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
WORKDIR /app
COPY --from=build /out .
RUN mkdir -m 700 /app/keys && chown "$APP_UID" /app/keys
USER $APP_UID
ENTRYPOINT ["dotnet", "RY.Api.dll"]
