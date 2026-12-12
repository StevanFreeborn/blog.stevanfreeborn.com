FROM mcr.microsoft.com/dotnet/sdk:11.0 AS setup-stage
WORKDIR /src
COPY Blog.Core/Blog.Core.csproj Blog.Core/
COPY Blog/Blog.csproj Blog/
RUN dotnet restore Blog/Blog.csproj
COPY Blog.Core/ Blog.Core/
COPY Blog/ Blog/
WORKDIR /src/Blog

FROM setup-stage AS development-stage
RUN apt-get update
RUN apt-get install -y unzip
RUN curl -sSL https://aka.ms/getvsdbgsh | /bin/sh /dev/stdin -v latest -l ~/vsdbg
CMD ["dotnet", "watch"]

FROM setup-stage AS build-stage
RUN dotnet publish Blog.csproj -c Release -o /app/dist

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS production-stage
WORKDIR /app
COPY --from=build-stage /app/dist ./
ENTRYPOINT ["dotnet", "Blog.dll"]
