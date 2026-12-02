# Stage 1: Build and publish ASP.NET Core 9 API
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj and restore NuGet packages first for layer caching
COPY ["HouseRenting.Postgres.Api.csproj", "./"]
RUN dotnet restore "HouseRenting.Postgres.Api.csproj"

# Copy remaining source code and publish
COPY . .
RUN dotnet publish "HouseRenting.Postgres.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

# Ensure uploads directory exists for the mounted volume
RUN mkdir -p /app/uploads

EXPOSE 5000

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "HouseRenting.Postgres.Api.dll"]