# Multi-stage build: compile with the full SDK image, run on the much smaller ASP.NET runtime image.

# ---------- build stage ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only the project files first and restore. Docker caches this layer, so NuGet packages are
# re-downloaded only when a .csproj or the central package versions change — not on every code edit.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FreightFlow.Domain/FreightFlow.Domain.csproj src/FreightFlow.Domain/
COPY src/FreightFlow.Application/FreightFlow.Application.csproj src/FreightFlow.Application/
COPY src/FreightFlow.Infrastructure/FreightFlow.Infrastructure.csproj src/FreightFlow.Infrastructure/
COPY src/FreightFlow.Web/FreightFlow.Web.csproj src/FreightFlow.Web/
RUN dotnet restore src/FreightFlow.Web/FreightFlow.Web.csproj

COPY src/ src/
RUN dotnet publish src/FreightFlow.Web/FreightFlow.Web.csproj -c Release -o /app/publish --no-restore

# ---------- runtime stage ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "FreightFlow.Web.dll"]
