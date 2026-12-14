using CAP_Core.Feedback;
using CAP.Avalonia.Services.Feedback;
using CAP.Avalonia.ViewModels.Feedback;
using Microsoft.Extensions.DependencyInjection;

namespace CAP.Avalonia.DI;

/// <summary>Registers the feedback payload handoff and dialog workflow.</summary>
public static class FeedbackFeatureExtensions
{
    /// <summary>Adds feedback without network clients, credentials or document access.</summary>
    public static IServiceCollection AddFeedbackFeature(this IServiceCollection services)
    {
        services.AddSingleton<IFeedbackTransport, GitHubFeedbackTransport>();
        services.AddSingleton<FeedbackDialogService>();
        services.AddTransient<FeedbackViewModel>();
        return services;
    }
}
