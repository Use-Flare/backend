FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG SERVICE
WORKDIR /src
COPY Shared Shared
COPY ${SERVICE} ${SERVICE}
RUN dotnet publish ${SERVICE}/${SERVICE}.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG SERVICE
WORKDIR /app
RUN if [ "$SERVICE" = Media ]; then apt-get update && apt-get install -y --no-install-recommends ffmpeg && rm -rf /var/lib/apt/lists/*; fi
COPY --from=build /out .
RUN mkdir tracks inbox && chown -R app:app tracks inbox
ENV SERVICE_NAME=$SERVICE
USER app
ENTRYPOINT ["sh","-c","exec dotnet \"$SERVICE_NAME.dll\""]
