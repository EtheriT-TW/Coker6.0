using System.Threading.Tasks;

namespace EtheriT.Coker.Application.Shared
{
    public interface ILlmsTxt
    {
        /// <summary>目前前台站台的 llms.txt 內容；全站禁止收錄或找不到站台時為 null。</summary>
        Task<string?> BuildAsync();
    }
}
