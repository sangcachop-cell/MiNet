using MiNet.Data.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Dtos
{
    public class UserWithFriendsCountDto
    {
        public User User { get; set; } = null!;
        public int FriendsCount { get; set; }

        // How many of the viewer's GitHub languages this user also has (0 when no stack data)
        public int SharedLanguages { get; set; }
    }
}
