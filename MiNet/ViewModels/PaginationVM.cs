namespace MiNet.ViewModels
{
    public class PaginationVM
    {
        public const int DefaultPageSize = 20;
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = DefaultPageSize;
        public int TotalCount { get; set; }
        public string Controller { get; set; } = string.Empty;
        public string Action { get; set; } = "Index";
        public string PageParameter { get; set; } = "page";
        public Dictionary<string, string> Filters { get; set; } = new();
        public int Skip => (Page - 1) * PageSize;
        public int TotalPages => Math.Max(1, (int)(((long)TotalCount + PageSize - 1) / PageSize));
        public bool HasPrevious => Page > 1;
        public bool HasNext => Page < TotalPages;

        public static PaginationVM Create(int page, string controller, Dictionary<string, string>? filters = null,
            string action = "Index") => new()
        {
            Page = Math.Clamp(page, 1, int.MaxValue / DefaultPageSize),
            Controller = controller,
            Action = action,
            Filters = filters ?? new()
        };
    }
}
