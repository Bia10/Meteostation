# Stage 1: Build the application
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy solution and package configuration files
COPY MeteoStation.slnx Directory.Build.props Directory.Packages.props global.json nuget.config ./

# Copy all project files preserving folder structure for restoring
COPY src/Core/MeteoStation.Abstractions/*.csproj ./src/Core/MeteoStation.Abstractions/
COPY src/Core/MeteoStation.Observability/*.csproj ./src/Core/MeteoStation.Observability/
COPY src/Config/MeteoStation.Configuration/*.csproj ./src/Config/MeteoStation.Configuration/
COPY src/Domain/MeteoStation.Meteorology/*.csproj ./src/Domain/MeteoStation.Meteorology/
COPY src/Domain/MeteoStation.Rules/*.csproj ./src/Domain/MeteoStation.Rules/
COPY src/Infrastructure/MeteoStation.Acquisition/*.csproj ./src/Infrastructure/MeteoStation.Acquisition/
COPY src/Infrastructure/MeteoStation.Hardware.Ft232h/*.csproj ./src/Infrastructure/MeteoStation.Hardware.Ft232h/
COPY src/Infrastructure/MeteoStation.Hardware.Sensors/*.csproj ./src/Infrastructure/MeteoStation.Hardware.Sensors/
COPY src/Infrastructure/MeteoStation.Storage.Jsonl/*.csproj ./src/Infrastructure/MeteoStation.Storage.Jsonl/
COPY src/Infrastructure/MeteoStation.Storage.Sqlite/*.csproj ./src/Infrastructure/MeteoStation.Storage.Sqlite/
COPY src/Application/MeteoStation.Pipeline/*.csproj ./src/Application/MeteoStation.Pipeline/
COPY src/App/MeteoStation.Host/*.csproj ./src/App/MeteoStation.Host/
COPY src/Tests/MeteoStation.Acquisition.Tests/*.csproj ./src/Tests/MeteoStation.Acquisition.Tests/
COPY src/Tests/MeteoStation.Configuration.Tests/*.csproj ./src/Tests/MeteoStation.Configuration.Tests/
COPY src/Tests/MeteoStation.Host.Tests/*.csproj ./src/Tests/MeteoStation.Host.Tests/
COPY src/Tests/MeteoStation.Meteorology.Tests/*.csproj ./src/Tests/MeteoStation.Meteorology.Tests/
COPY src/Tests/MeteoStation.Pipeline.Tests/*.csproj ./src/Tests/MeteoStation.Pipeline.Tests/
COPY src/Tests/MeteoStation.Rules.Tests/*.csproj ./src/Tests/MeteoStation.Rules.Tests/
COPY src/Tests/MeteoStation.Storage.Sqlite.Tests/*.csproj ./src/Tests/MeteoStation.Storage.Sqlite.Tests/

# Restore dependencies
RUN dotnet restore MeteoStation.slnx

# Copy the rest of the source code
COPY src/ ./src/

# Publish the Host application
RUN dotnet publish src/App/MeteoStation.Host/MeteoStation.Host.csproj -c Release -o /app/publish --no-restore

# Stage 2: Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Expose the port the app runs on
EXPOSE 5080
ENV ASPNETCORE_URLS=http://+:5080
ENV DOTNET_ENVIRONMENT=Production

# Run the app
ENTRYPOINT ["./MeteoStation.Host"]
