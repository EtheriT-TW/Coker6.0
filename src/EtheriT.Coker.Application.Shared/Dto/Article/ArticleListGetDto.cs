using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EtheriT.Coker.Application.Shared.Dto.Article
{
    public class ArticleListGetDto
    {
        public bool HasPendingImportReview { get; set; }
        public long Id { get; set; }
        public long FK_WebsiteId { get; set; }
        public string? Title { get; set; }
        public string? Subtitle { get; set; }
        public string? Description { get; set; }
        public string? LinkUrl { get; set; }
        public double? Longitude { get; set; }
        public double? Latitude { get; set; }
        public bool Visible { get; set; }
        public bool Available { get; set; }
        public int SerNO { get; set; }
        public int Popular { get; set; }
        public bool PopularVisible { get; set; }
        public DateTime? NodeDate { get; set; }
        public DateTime? EventStartDate { get; set; }
        public DateTime? EventEndDate { get; set; }
        public string? SaveHtml { get; set; }
        public string? SaveCss { get; set; }
        public string? Html { get; set; }
        public string? Css { get; set; }
        public string? DataJson { get; set; }
        public DateTime? StartTime { get; set; }
        public DateTime? EndTime { get; set; }
        public bool permanent { get; set; }
        public string Tags { get; set; }
        public DateTime? LastModificationTime { get; set; }
    }
}
