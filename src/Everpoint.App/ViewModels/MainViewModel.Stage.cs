using System.Windows.Input;

namespace Everpoint.App.ViewModels;

/// <summary>
/// The stage: everything but the neck (and the song's video) put away on a darkened screen with the logo glowing,
/// to record the song being played. The view does the moving; here is only whether it is on.
/// </summary>
public sealed partial class MainViewModel
{
    private bool _isStage;
    private ICommand? _stageCommand, _leaveStageCommand;

    public bool IsStage
    {
        get => _isStage;
        set
        {
            if (value && !IsPlayView) value = false; // only the song in Play goes on stage
            if (!SetField(ref _isStage, value)) return;
            OnPropertyChanged(nameof(ShowsNeck));
        }
    }

    /// <summary>On stage and back.</summary>
    public ICommand StageCommand => _stageCommand ??= new RelayCommand(() => IsStage = !IsStage);

    /// <summary>Off the stage (Esc); nothing happens when it isn't on.</summary>
    public ICommand LeaveStageCommand => _leaveStageCommand ??= new RelayCommand(() => IsStage = false);
}
