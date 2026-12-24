
namespace EtheriT.Coker.Application.Shared.Dto.Files
{
    public class FileChangeSortDto
    {
        public long id { get; set; }
        public long sid {  get; set; }
        public int SerNo { get; set; }
        /// <summary>檔案用途；同一檔案可同時用在編號相同的商品與規格，未指定時不區分。</summary>
        public int? Type { get; set; }
    }
}
