using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Models
{
    public class Comment
    {
        public int Id { get; set; }
        public String Content { get; set; } = string.Empty;
        public DateTime DateCreated { get; set; }
        public DateTime DateUpdated { get; set; }

        //Foreign keys
        public int PostId { get; set; }
        public int UserId { get; set; }

        //Navigation properties
        public Post Post { get; set; } = null!;
        public User User { get; set; } = null!;  
    }
}
