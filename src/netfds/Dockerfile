FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Packages.props Directory.Build.props netfds.slnx ./
COPY THIRD-PARTY-NOTICES.md ./
COPY third-party/ third-party/
COPY src/ src/
RUN dotnet restore src/netfds/netfds.csproj
RUN dotnet publish src/netfds/netfds.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app

# curl is used by the compose health check.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
RUN mkdir -p /data

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV NETFDS__DATA_DIRECTORY=/data

EXPOSE 8080
VOLUME ["/data"]

ENTRYPOINT ["dotnet", "netfds.dll"]

