# Kvasir in a container, for hosted mode (Kvasir__Mode=Hosted).
# Build from the repository root:  docker build -f src/Kvasir.Web/Dockerfile -t kvasir .
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["nuget.config", "global.json", "Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["src", "src"]
# The prompts and templates are part of the app: the web project copies them next to its binaries.
# Nothing under context/ goes into the image: reference notes are each user's own, added in Settings.
COPY ["prompts", "prompts"]
COPY ["templates", "templates"]
RUN dotnet restore "src/Kvasir.Web/Kvasir.Web.csproj"
RUN dotnet publish "src/Kvasir.Web/Kvasir.Web.csproj" -c "$BUILD_CONFIGURATION" -o /app/publish /p:UseAppHost=false --no-restore

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Kvasir.Web.dll"]
