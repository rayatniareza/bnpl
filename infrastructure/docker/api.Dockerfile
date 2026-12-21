FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src
COPY Directory.*.props global.json ./
COPY backend/src/Host/RY.Api/*.csproj backend/src/Host/RY.Api/packages.lock.json backend/src/Host/RY.Api/
COPY backend/src/BuildingBlocks/RY.SharedKernel/*.csproj backend/src/BuildingBlocks/RY.SharedKernel/packages.lock.json backend/src/BuildingBlocks/RY.SharedKernel/
COPY backend/src/BuildingBlocks/RY.DocumentImages/*.csproj backend/src/BuildingBlocks/RY.DocumentImages/packages.lock.json backend/src/BuildingBlocks/RY.DocumentImages/
COPY backend/src/Modules/Audit/RY.Audit/*.csproj backend/src/Modules/Audit/RY.Audit/packages.lock.json backend/src/Modules/Audit/RY.Audit/
COPY backend/src/Modules/Identity/RY.Identity/*.csproj backend/src/Modules/Identity/RY.Identity/packages.lock.json backend/src/Modules/Identity/RY.Identity/
COPY backend/src/Modules/Customers/RY.Customers/*.csproj backend/src/Modules/Customers/RY.Customers/packages.lock.json backend/src/Modules/Customers/RY.Customers/
COPY backend/src/Modules/Merchants/RY.Merchants/*.csproj backend/src/Modules/Merchants/RY.Merchants/packages.lock.json backend/src/Modules/Merchants/RY.Merchants/
COPY backend/src/Modules/Organizations/RY.Organizations/*.csproj backend/src/Modules/Organizations/RY.Organizations/packages.lock.json backend/src/Modules/Organizations/RY.Organizations/
COPY backend/src/Modules/Ledger/RY.Ledger/*.csproj backend/src/Modules/Ledger/RY.Ledger/packages.lock.json backend/src/Modules/Ledger/RY.Ledger/
COPY backend/src/Modules/Products/RY.Products/*.csproj backend/src/Modules/Products/RY.Products/packages.lock.json backend/src/Modules/Products/RY.Products/
COPY backend/src/Modules/Risk/RY.Risk/*.csproj backend/src/Modules/Risk/RY.Risk/packages.lock.json backend/src/Modules/Risk/RY.Risk/
COPY backend/src/Modules/Credit/RY.Credit/*.csproj backend/src/Modules/Credit/RY.Credit/packages.lock.json backend/src/Modules/Credit/RY.Credit/
COPY backend/src/Modules/Payments/RY.Payments/*.csproj backend/src/Modules/Payments/RY.Payments/packages.lock.json backend/src/Modules/Payments/RY.Payments/
COPY backend/src/Modules/Orders/RY.Orders/*.csproj backend/src/Modules/Orders/RY.Orders/packages.lock.json backend/src/Modules/Orders/RY.Orders/
COPY backend/src/Modules/Lending/RY.Lending/*.csproj backend/src/Modules/Lending/RY.Lending/packages.lock.json backend/src/Modules/Lending/RY.Lending/
COPY backend/src/Modules/Treasury/RY.Treasury/*.csproj backend/src/Modules/Treasury/RY.Treasury/packages.lock.json backend/src/Modules/Treasury/RY.Treasury/
COPY backend/src/Modules/Settlement/RY.Settlement/*.csproj backend/src/Modules/Settlement/RY.Settlement/packages.lock.json backend/src/Modules/Settlement/RY.Settlement/
COPY backend/src/Modules/Reconciliation/RY.Reconciliation/*.csproj backend/src/Modules/Reconciliation/RY.Reconciliation/packages.lock.json backend/src/Modules/Reconciliation/RY.Reconciliation/
COPY backend/src/Modules/Collections/RY.Collections/*.csproj backend/src/Modules/Collections/RY.Collections/packages.lock.json backend/src/Modules/Collections/RY.Collections/
COPY backend/src/Modules/Notifications/RY.Notifications/*.csproj backend/src/Modules/Notifications/RY.Notifications/packages.lock.json backend/src/Modules/Notifications/RY.Notifications/
RUN dotnet restore backend/src/Host/RY.Api --locked-mode
COPY backend/src backend/src
RUN dotnet publish backend/src/Host/RY.Api --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
WORKDIR /app
COPY --from=build /out .
RUN mkdir -m 700 /app/keys && chown "$APP_UID" /app/keys
USER $APP_UID
ENTRYPOINT ["dotnet", "RY.Api.dll"]
