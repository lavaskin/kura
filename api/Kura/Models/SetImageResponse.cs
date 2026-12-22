using Kura.Data;

namespace Kura.Models;

public sealed record SetImageResponse(int Id, string Sha256, MediaType MediaType);
