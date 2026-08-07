FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY . .
RUN dotnet restore src/TaskApp.Scheduler/TaskApp.Scheduler.csproj --configfile NuGet.Config
RUN dotnet publish src/TaskApp.Scheduler/TaskApp.Scheduler.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER app
ENTRYPOINT ["dotnet", "TaskApp.Scheduler.dll"]
