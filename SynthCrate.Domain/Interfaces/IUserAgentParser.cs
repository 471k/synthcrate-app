namespace SynthCrate.Domain.Interfaces;

public interface IUserAgentParser
{
    (string? DeviceType, string? Browser, string? Os) Parse(string? userAgent);
}
