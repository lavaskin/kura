using Kura.Adding;
using Kura.Desktop;
using Kura.Folders;
using Kura.Indexing;
using Kura.Suggestions;
using Kura.Tags;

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
		services.AddSingleton<Danbooru>();
		services.AddSingleton<SuggestionService>();
		services.AddSingleton<Trash>();
		services.AddSingleton<LibraryTrash>();
		services.AddSingleton<FileManager>();
		services.AddSingleton<FolderPicker>();
		services.AddSingleton<ImageService>();
		services.AddSingleton<SetService>();
		services.AddSingleton<DeletionService>();
		services.AddSingleton<DuplicateService>();
		services.AddSingleton<SimilarService>();
		services.AddSingleton<UnreadableFileService>();
		services.AddSingleton<TagService>();
		services.AddSingleton<ImageTagService>();
		services.AddSingleton<CategoryService>();
		services.AddSingleton<PresetService>();
		services.AddSingleton<BucketService>();
		services.AddSingleton<ImportService>();
		services.AddSingleton<TidyService>();
		services.AddSingleton<AdditionService>();
		return services;
	}
}
