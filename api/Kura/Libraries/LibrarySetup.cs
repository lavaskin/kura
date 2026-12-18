using Kura.Desktop;
using Kura.Indexing;

namespace Kura.Libraries;

public static class LibrarySetup
{
	public static IServiceCollection AddLibraries(this IServiceCollection services, IConfiguration configuration)
	{
		services.Configure<KuraOptions>(configuration.GetSection(KuraOptions.Section));
		services.AddSingleton<LibraryList>();
		services.AddSingleton<LibraryChanges>();
		services.AddSingleton<PauseGate>();
		services.AddSingleton<BackgroundWork>();
		services.AddSingleton<Ffmpeg>();
		services.AddSingleton<MediaReader>();
		services.AddSingleton<LibraryService>();
		services.AddHostedService(provider => provider.GetRequiredService<LibraryService>());
		services.AddSingleton<Trash>();
		services.AddSingleton<FileManager>();
		services.AddSingleton<FolderPicker>();
		services.AddSingleton<ImageService>();
		return services;
	}
}
