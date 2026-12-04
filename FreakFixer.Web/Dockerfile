FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY FreakFixer.Web/FreakFixer.Web.csproj FreakFixer.Web/
RUN dotnet restore FreakFixer.Web/FreakFixer.Web.csproj
COPY FreakFixer.Web/ FreakFixer.Web/
RUN dotnet publish FreakFixer.Web/FreakFixer.Web.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "FreakFixer.Web.dll"]
