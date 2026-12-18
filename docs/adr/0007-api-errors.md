# 0007: Every API error is `{ "error": "..." }`

The site shows an API error's message as it is, so every error the API sends has the same body, `{ "error": "..." }` (`ErrorResponse`), written for the person using kura. ASP.NET Core answers several errors on its own, in shapes the site can't read, and `api/Kura/Http/ApiErrors.cs` takes each of them over in one place.

## No ProblemDetails

ASP.NET Core's defaults answer an exception, and `[ApiController]`'s client errors (a bare `NotFound()`, a 415 for a body that isn't JSON), with ProblemDetails, which has no `error` property. `SuppressMapClientErrors` turns the client errors back into empty responses, and the exception handler writes an `ErrorResponse` itself rather than through `AddProblemDetails`, which isn't registered. Adding it back would bring ProblemDetails back for exceptions. `api/Kura/Http/ApiErrors.cs` (`AddApiErrors`, `UseApiErrors`)

## An exception's message stays in the log

An unhandled exception is a 500 with one message, "Couldn't do that: something went wrong in kura.", never the exception's own: it's written for a developer, and can name paths and internals. The exception handler middleware logs the exception. `api/Kura/Http/ApiErrors.cs` (`Unexpected`)

## Empty `/api` errors get a body from status code pages

Routing's 404 for an address no controller answers, its 405 for a wrong method, the 415, and a controller's bare `NotFound()` all arrive empty, and `UseStatusCodePages` writes one message for each status. It only writes under `/api`: a page address that isn't one (a missing script) keeps its empty 404. A refusal a service knows the reason for has its own message instead, and status code pages leaves a response with a body alone. `api/Kura/Http/ApiErrors.cs` (`MessageFor`)

## Services refuse by throwing, and one filter writes the refusal

A service that refuses a request (a folder that doesn't exist, a library that isn't there) throws a `RefusedException` with the status and the message, often from deep inside the work, and an MVC exception filter turns it into that status with an `ErrorResponse`. So a controller stays a line that binds the request and calls the service, rather than checking a result for every way it can be refused. It's a filter rather than the exception handler, so an unexpected exception still gets the 500 above and goes to the log, while a refusal doesn't. `api/Kura/Http/RefusedException.cs`, `api/Kura/Http/ApiErrors.cs` (`Refusals`)

## Model binding only refuses a request it can't read

A body that isn't valid JSON for its request record is a 400 naming the field it stopped at ("The request couldn't be read (count)."), rather than `[ApiController]`'s ProblemDetails. MVC's implicit `[Required]` on non-nullable properties is off (`SuppressImplicitRequiredAttributeForNonNullableReferenceTypes`), so a missing or empty value isn't refused in MVC's words ("The Path field is required."): it reaches the service, which refuses it in kura's ("Couldn't add the library: choose a folder."). `api/Kura/Http/ApiErrors.cs` (`AddApiErrors`)
