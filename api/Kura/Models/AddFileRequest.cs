namespace Kura.Models;

public sealed record AddFileRequest(string? Name, long? Modified, string? Source);
