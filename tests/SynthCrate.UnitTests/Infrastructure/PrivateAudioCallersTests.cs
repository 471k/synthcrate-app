using System.Reflection;
using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.AiDetection;

namespace SynthCrate.UnitTests.Infrastructure;

/// <summary>
/// Private audio bucket P2 (PD4): every class that touches audio objects takes <see cref="IAudioStorage"/> and cannot
/// reach the public bucket at all, because <see cref="IR2Service"/> isn't among its dependencies.
/// </summary>
public class PrivateAudioCallersTests
{
    public static TheoryData<Type> AudioCallers =>
    [
        typeof(StartOriginalUploadHandler),
        typeof(CompleteOriginalUploadHandler),
        typeof(HashOriginalJob),
        typeof(IncomingAudioCleanupJob),
        typeof(AiDetectionDispatchJob),
        typeof(AiDetectionReadiness),
    ];

    [Theory]
    [MemberData(nameof(AudioCallers))]
    public void EachAudioCaller_TakesTheAudioStorage_AndNotThePublicBucket(Type caller)
    {
        ParameterInfo[] parameters = caller.GetConstructors().Single().GetParameters();
        parameters.Should().Contain(p => p.ParameterType == typeof(IAudioStorage));
        parameters.Should().NotContain(p => p.ParameterType == typeof(IR2Service));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void AiDetectionReadiness_NeedsTheDetectorAndTheAudioStorage(bool detectorConfigured, bool audioConfigured, bool expected)
    {
        IAiMusicDetector detector = Substitute.For<IAiMusicDetector>();
        detector.IsConfigured.Returns(detectorConfigured);
        IAudioStorage audio = audioConfigured ? Substitute.For<IAudioStorage>() : new NullAudioStorage();
        if (audioConfigured) audio.IsConfigured.Returns(true);

        new AiDetectionReadiness(detector, audio).IsConfigured.Should().Be(expected);
    }
}
