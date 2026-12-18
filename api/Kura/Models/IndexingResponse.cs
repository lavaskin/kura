namespace Kura.Models;

public sealed record IndexingResponse(int Done, int Found, bool Paused);
