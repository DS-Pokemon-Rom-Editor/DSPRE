using System.Collections.Generic;
using System.Threading.Tasks;

namespace DSPRE.Avalonia.Data
{
    public sealed record CodeCompletion(string Label, string InsertText, string Detail, string Documentation);

    public sealed record CodeSignature(string Label, string Documentation, int ActiveStart, int ActiveEnd);

    /// <summary>Code editor popups. Lines and columns count from 1, and hover is Markdown.</summary>
    public interface ICodeAssistSource
    {
        Task<IReadOnlyList<CodeCompletion>> CompletionAsync(int line, int column);
        Task<CodeSignature> SignatureAsync(int line, int column);
        Task<string> HoverAsync(int line, int column);
    }
}
