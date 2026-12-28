# Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/GrainRoute.Api/GrainRoute.Api.csproj
RUN dotnet publish src/GrainRoute.Api/GrainRoute.Api.csproj -c Release -o /app --no-restore

# Run
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends wget && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "GrainRoute.Api.dll"]
