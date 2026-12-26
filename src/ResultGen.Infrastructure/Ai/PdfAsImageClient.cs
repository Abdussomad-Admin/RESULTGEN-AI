using Microsoft.Extensions.AI;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace ResultGen.Infrastructure.Ai;

/// <summary>Google's OpenAI-compatible endpoint refuses the "file" part that the library uses for a PDF (HTTP 400, checked on
/// 26 December 2026), but accepts the same PDF as an "image_url" part. This only changes how a PDF is wrapped.</summary>
internal sealed class PdfAsImageClient(IChatClient inner) : DelegatingChatClient(inner)
{
    public override Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        foreach (var content in list.SelectMany(m => m.Contents).OfType<DataContent>().Where(c => c.MediaType == "application/pdf"))
            content.RawRepresentation = ChatMessageContentPart.CreateImagePart(BinaryData.FromBytes(content.Data), content.MediaType);
        return base.GetResponseAsync(list, options, cancellationToken);
    }
}
