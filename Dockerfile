# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy csproj and restore
COPY ["EventIngestion.Api/EventIngestion.Api.csproj", "EventIngestion.Api/"]
RUN dotnet restore "EventIngestion.Api/EventIngestion.Api.csproj"

# Copy everything else and build
COPY . .
WORKDIR "/src/EventIngestion.Api"
RUN dotnet build "EventIngestion.Api.csproj" -c Release -o /app/build

# Publish stage
FROM build AS publish
RUN dotnet publish "EventIngestion.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=publish /app/publish .

# Expose port
EXPOSE 3000
ENV ASPNETCORE_URLS=http://+:3000

ENTRYPOINT ["dotnet", "EventIngestion.Api.dll"]
