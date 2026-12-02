ARG DOTNET_TAG=10.0
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_TAG} AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/APIQA.Domain ./APIQA.Domain
COPY src/APIQA.Application ./APIQA.Application
COPY src/APIQA.Infrastructure ./APIQA.Infrastructure
COPY src/APIQA.API ./APIQA.API
RUN dotnet publish APIQA.API/APIQA.API.csproj -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_TAG}
WORKDIR /app
COPY --from=build /out ./
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --retries=8 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health HTTP/1.0\r\n\r\n" >&3 && head -n1 <&3 | grep -q 200'
ENTRYPOINT ["dotnet", "APIQA.API.dll"]
