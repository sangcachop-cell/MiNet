namespace MiNet.ViewModels.Home
{
    public class PostVM
    {
        public string Content { get; set; } = string.Empty;
        public IFormFile? Image { get; set; }
    }
}
