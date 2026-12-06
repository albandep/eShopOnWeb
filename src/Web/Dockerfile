# RUN ALL CONTAINERS FROM ROOT (folder with .sln file):
# docker-compose build
# docker-compose up
#
# RUN JUST THIS CONTAINER FROM ROOT (folder with .sln file):
# docker build --pull -t web -f src/Web/Dockerfile .
#
# RUN COMMAND
#  docker run --name eshopweb --rm -it -p 5106:5106 web
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /app

COPY . .
WORKDIR /app/src/Web
RUN dotnet restore

RUN dotnet publish -c Release -p:UseAppHost=false -o out

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app/src/Web/out ./
ARG IMAGE_REVISION=unversioned
ENV ESHOP_IMAGE_REVISION=$IMAGE_REVISION

# Optional: Set this here if not setting it from docker-compose.yml
# ENV ASPNETCORE_ENVIRONMENT Development

ENTRYPOINT ["dotnet", "Web.dll"]
