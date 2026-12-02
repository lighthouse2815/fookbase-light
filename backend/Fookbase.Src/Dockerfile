FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/Directory.Build.props backend/Directory.Build.props
COPY backend/Fookbase.Src/Fookbase.Api.csproj backend/Fookbase.Src/
RUN dotnet restore backend/Fookbase.Src/Fookbase.Api.csproj

COPY backend/Fookbase.Src/ backend/Fookbase.Src/
RUN dotnet publish backend/Fookbase.Src/Fookbase.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

COPY .config/dotnet-tools.json .config/dotnet-tools.json
RUN dotnet tool restore \
    && ConnectionStrings__FookbaseDatabase='Host=localhost;Database=fookbase_design;Username=design;Password=design-only' \
       dotnet tool run dotnet-ef migrations script --idempotent --no-build --configuration Release \
       --project backend/Fookbase.Src --startup-project backend/Fookbase.Src --output /app/migrations.sql \
    && find backend/Fookbase.Src/Code/Persistence/Migrations -maxdepth 1 -name '*.cs' ! -name '*.Designer.cs' -printf '%f\n' \
       | sed -nE 's/^([0-9]{14}_.+)\.cs$/\1/p' | sort > /app/migration-ids.txt

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:5000 \
    DOTNET_RUNNING_IN_CONTAINER=true

RUN apt-get update \
    && apt-get install --no-install-recommends -y ffmpeg \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd --gid 10001 fookbase \
    && useradd --uid 10001 --gid fookbase --create-home --shell /usr/sbin/nologin fookbase \
    && mkdir -p /var/fookbase/data-protection-keys \
    && chown -R fookbase:fookbase /var/fookbase

COPY --from=build --chown=fookbase:fookbase /app/publish/ ./
COPY --from=build /app/migrations.sql /app/migration-ids.txt /app/deploy/

USER fookbase
EXPOSE 5000

ENTRYPOINT ["dotnet", "Fookbase.Api.dll"]
