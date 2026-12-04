FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY FreakFixer.Api/FreakFixer.Api.csproj FreakFixer.Api/
RUN dotnet restore FreakFixer.Api/FreakFixer.Api.csproj
COPY FreakFixer.Api/ FreakFixer.Api/
RUN dotnet publish FreakFixer.Api/FreakFixer.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FreakFixer.Api.dll"]
