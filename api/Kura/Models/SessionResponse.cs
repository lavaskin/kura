namespace Kura.Models;

public sealed record SessionResponse(DeviceKind Device, bool SignedIn, bool PasswordSet, bool Network, string? Address);
