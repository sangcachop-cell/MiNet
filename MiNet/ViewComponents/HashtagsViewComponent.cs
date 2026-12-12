using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Services;

namespace MiNet.ViewComponents
{
    public class HashtagsViewComponent : ViewComponent
    {
        private readonly IHashtagsService _hashtagsService;
        public HashtagsViewComponent(IHashtagsService hashtagsService) => _hashtagsService = hashtagsService;
        public async Task<IViewComponentResult> InvokeAsync() => View(await _hashtagsService.GetTrendingHashtagsAsync(3));
    }
}
