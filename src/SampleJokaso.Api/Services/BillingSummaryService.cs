namespace SampleJokaso.Api.Services
{
    /// <summary>人槽の区分（5〜10／11〜30／31〜50人槽）。ブロワー不良・清掃一覧の「今回の点検」の件数に使う</summary>
    public static class BillingSummaryService
    {
        public static readonly string[] Tiers = { "5人槽〜10人槽", "11人槽〜30人槽", "31人槽〜50人槽", "51人槽以上", "人槽 未登録" };

        public static string TierOf(int capacity) =>
            capacity <= 0 ? "人槽 未登録" : capacity <= 10 ? Tiers[0] : capacity <= 30 ? Tiers[1] : capacity <= 50 ? Tiers[2] : Tiers[3];
    }
}
