using Everpoint.App.Localization;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Speed up (experimental): the loop plays over and over, and every few times round the speed goes up a little, from
/// where the slider is to a goal. Nothing listens to the guitar: it is a patient metronome, not a judge.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Music is playing: the screen is busy drawing the neck and the tab.</summary>
    public bool IsSoundPlaying => PhraseState == PlayState.Playing || _arpeggioPlaying || IsMetronomeRunning;

    private bool _isSpeedTrainer;
    private int _passes;
    private Choice _trainerGoal = null!, _trainerStep = null!, _trainerEvery = null!;

    public IReadOnlyList<Choice> TrainerGoals { get; } = [.. new[] { 80, 100, 120, 150 }.Select(p => new Choice(p, $"{p} %", ""))];
    public IReadOnlyList<Choice> TrainerSteps { get; } = [.. new[] { 5, 10 }.Select(p => new Choice(p, $"+{p} %", ""))];
    public IReadOnlyList<Choice> TrainerEveries { get; } = [.. new[] { 1, 2, 4 }.Select(n => new Choice(n, $"×{n}", ""))];

    private void InitTrainer() => (_trainerGoal, _trainerStep, _trainerEvery) = (TrainerGoals[1], TrainerSteps[0], TrainerEveries[1]);

    public Choice SelectedTrainerGoal { get => _trainerGoal; set { if (value is not null && SetField(ref _trainerGoal, value)) OnTrainerChanged(); } }
    public Choice SelectedTrainerStep { get => _trainerStep; set { if (value is not null && SetField(ref _trainerStep, value)) OnTrainerChanged(); } }
    public Choice SelectedTrainerEvery { get => _trainerEvery; set { if (value is not null && SetField(ref _trainerEvery, value)) OnTrainerChanged(); } }

    private int Goal => (int)SelectedTrainerGoal.Value;

    /// <summary>On: loops, and speeds up as it goes round. A goal already reached starts again from 70 % of it.</summary>
    public bool IsSpeedTrainer
    {
        get => _isSpeedTrainer;
        set
        {
            if (value && _phrase.IsEmpty) value = false;
            if (!SetField(ref _isSpeedTrainer, value)) return;
            _passes = 0;
            if (!value)
            {
                Status = "";
                return;
            }
            if (!IsLooping) IsLooping = true;
            if (SpeedPercent >= Goal) SpeedPercent = Math.Max(10, Math.Round(Goal * 0.7 / 5) * 5);
            ShowTrainer();
        }
    }

    private void OnTrainerChanged()
    {
        _passes = 0;
        if (IsSpeedTrainer) ShowTrainer();
    }

    private void ShowTrainer() => Status = string.Format(Strings.Trainer_Status, SpeedPercent, Goal, _passes + 1, (int)SelectedTrainerEvery.Value);

    /// <summary>The loop has gone round once more.</summary>
    internal void OnLoopPassed()
    {
        if (!IsSpeedTrainer) return;
        if (!IsLooping)
        {
            IsSpeedTrainer = false;
            return;
        }
        if (++_passes < (int)SelectedTrainerEvery.Value)
        {
            ShowTrainer();
            return;
        }
        _passes = 0;
        var next = Math.Min(Goal, SpeedPercent + (int)SelectedTrainerStep.Value);
        if (next > SpeedPercent) SpeedPercent = next;
        if (SpeedPercent < Goal)
        {
            ShowTrainer();
            return;
        }
        // there: it stays at the goal, playing on
        _isSpeedTrainer = false;
        OnPropertyChanged(nameof(IsSpeedTrainer));
        Status = string.Format(Strings.Trainer_Done, Goal);
    }
}
