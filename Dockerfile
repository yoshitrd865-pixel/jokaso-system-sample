FROM mcr.microsoft.com/dotnet/aspnet:10.0-preview AS base
WORKDIR /app
EXPOSE 8080
# 日本語フォントのインストール（QuestPDF用）
RUN apt-get update && apt-get install -y fonts-noto-cjk tzdata && rm -rf /var/lib/apt/lists/*
# サーバーの時計を、日本時間にする（点検日・保存時刻・「当日」の判定が、日本の日付と一致するように）
ENV TZ=Asia/Tokyo

FROM mcr.microsoft.com/dotnet/sdk:10.0-preview AS build
WORKDIR /src
COPY ["src/SampleJokaso.Api/SampleJokaso.Api.csproj", "src/SampleJokaso.Api/"]
COPY ["src/SampleJokaso.Core/SampleJokaso.Core.csproj", "src/SampleJokaso.Core/"]
COPY ["src/SampleJokaso.Infrastructure/SampleJokaso.Infrastructure.csproj", "src/SampleJokaso.Infrastructure/"]
RUN dotnet restore "src/SampleJokaso.Api/SampleJokaso.Api.csproj"
COPY . .
WORKDIR "/src/src/SampleJokaso.Api"
RUN dotnet build "SampleJokaso.Api.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SampleJokaso.Api.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "SampleJokaso.Api.dll"]