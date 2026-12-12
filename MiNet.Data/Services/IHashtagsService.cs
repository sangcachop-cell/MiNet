using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Services
{
    public interface IHashtagsService
    {
        Task ProcessHashtagsForNewPostAsync(string content);
        Task ProcessHashtagsForRemovedPostAsync(string content);
        Task ProcessHashtagsForUpdatedPostAsync(string oldContent, string newContent);
        Task<List<MiNet.Data.Models.Hashtag>> GetTrendingHashtagsAsync(int take = 3);
    }
}
