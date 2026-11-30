namespace Everpoint.Core.Contracts;

/// <summary>Ability "can be heard".</summary>
public interface IPlayable
{
    void Play(IAudioPlayer player);
}
