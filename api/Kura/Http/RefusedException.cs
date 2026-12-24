namespace Kura.Http;

public sealed class RefusedException(int status, string message) : Exception(message)
{
	public int Status { get; } = status;

	public static RefusedException BadRequest(string message) => new(StatusCodes.Status400BadRequest, message);

	public static RefusedException NotFound(string message) => new(StatusCodes.Status404NotFound, message);

	public static RefusedException Conflict(string message) => new(StatusCodes.Status409Conflict, message);

	public static RefusedException Unauthorized(string message) => new(StatusCodes.Status401Unauthorized, message);

	public static RefusedException TooManyRequests(string message) => new(StatusCodes.Status429TooManyRequests, message);

	public static RefusedException Unreadable(string field) => new(StatusCodes.Status400BadRequest, ApiErrors.CouldntRead(field));
}
