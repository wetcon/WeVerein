FROM node:24-alpine AS frontend
WORKDIR /frontend

COPY code/frontend/package.json code/frontend/package-lock.json ./
RUN npm ci

COPY code/frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY code/backend/WeVerein.Api/WeVerein.Api.csproj code/backend/WeVerein.Api/
RUN dotnet restore code/backend/WeVerein.Api/WeVerein.Api.csproj

COPY code/backend/WeVerein.Api/ code/backend/WeVerein.Api/
COPY --from=frontend /frontend/dist/ code/frontend/dist/
RUN dotnet publish code/backend/WeVerein.Api/WeVerein.Api.csproj \
    --configuration Release \
    --no-restore \
    -p:SkipFrontendBuild=true \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "WeVerein.Api.dll", "--urls", "http://+:8080"]
