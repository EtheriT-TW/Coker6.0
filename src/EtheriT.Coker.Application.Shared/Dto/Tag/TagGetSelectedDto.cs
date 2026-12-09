
namespace EtheriT.Coker.Application.Shared.Dto.Tag
{
    public class TagGetSelectedDto
    {
        public long? Id { get; set; }
        public long FK_TId { get; set; }
        public string Tag_Name { get; set; }
        public int? count { get; set; }
        public bool IsBrand { get; set; }
    }
}
