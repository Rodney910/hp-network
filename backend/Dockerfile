FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src
COPY requirements.txt ./
COPY HpNetwork.Api/HpNetwork.Api/HpNetwork.Api.csproj HpNetwork.Api/HpNetwork.Api/
WORKDIR /src/HpNetwork.Api/HpNetwork.Api
RUN dotnet restore HpNetwork.Api.csproj
COPY HpNetwork.Api/HpNetwork.Api/ ./
RUN dotnet publish HpNetwork.Api.csproj -c Release --no-restore -p:UseAppHost=false -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble
WORKDIR /app
COPY requirements.txt ./
RUN apt-get update \
    && apt-get install -y --no-install-recommends python3-venv ca-certificates \
    && rm -rf /var/lib/apt/lists/* \
    && python3 -m venv /opt/instagram \
    && /opt/instagram/bin/python -m pip install --no-cache-dir -r requirements.txt \
    && install -d -o app -g app /home/haronavi
COPY --from=build /out/ ./
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Instagram__Instaloader__Python=/opt/instagram/bin/python \
    BlogFeed__File=/home/haronavi/ameblo.json \
    Profiles__Directory=/home/haronavi/profiles
EXPOSE 8080
USER app
RUN /opt/instagram/bin/python -I -B -c "import instaloader, truststore" \
    && test -r Scraping/instaloader_worker.py
ENTRYPOINT ["dotnet", "HpNetwork.Api.dll"]
