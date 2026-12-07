# Build context is the repo root (so this can restore the TraceLinq.Data project reference too).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY TraceLinq.Api/TraceLinq.Api.csproj TraceLinq.Api/
COPY TraceLinq.Data/TraceLinq.Data.csproj TraceLinq.Data/
RUN dotnet restore TraceLinq.Api/TraceLinq.Api.csproj
COPY TraceLinq.Api/ TraceLinq.Api/
COPY TraceLinq.Data/ TraceLinq.Data/
RUN dotnet publish TraceLinq.Api/TraceLinq.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "TraceLinq.Api.dll"]
