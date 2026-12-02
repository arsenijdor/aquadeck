using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AquaDeck.App.ViewModels;

namespace AquaDeck.App.Views;

/// <summary>
/// Креатор: усе малювання живе в PixelCanvas і CreatorViewModel, тут — лише
/// переклад «клавіша → дія»: латиниця й цифри для тексту, Ctrl+Z/Y для undo.
/// </summary>
public partial class CreatorView : UserControl
{
    public CreatorView()
    {
        InitializeComponent();

        Board.PixelPressed += (x, y, button) => Vm?.BeginStroke(x, y, button);
        Board.PixelMoved += (x, y) => Vm?.ContinueStroke(x, y);
        Board.PixelReleased += (_, _) => Vm?.EndStroke();

        Board.PreviewTextInput += OnBoardTextInput;
        Board.KeyDown += OnBoardKeyDown;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private CreatorViewModel? Vm => DataContext as CreatorViewModel;

    /// <summary>
    /// Стрілки — кадри (права на останньому створює новий), пробіл — грати/стоп.
    /// Коли фокус у полі назви, не втручаємось: там стрілки рухають курсор.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBoxBase) return;
        if (Vm is not { } vm) return;

        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        int step = shift ? 4 : 1;

        // виділене «в руці»: стрілки рухають його, а не кадри
        if (vm.HasFloatingSelection)
        {
            switch (e.Key)
            {
                case Key.Left:
                    vm.NudgeSelection(-step, 0);
                    e.Handled = true;
                    return;
                case Key.Right when control:
                    vm.CopyFloatingToNext();
                    e.Handled = true;
                    return;
                case Key.Right:
                    vm.NudgeSelection(step, 0);
                    e.Handled = true;
                    return;
                case Key.Up:
                    vm.NudgeSelection(0, -step);
                    e.Handled = true;
                    return;
                case Key.Down:
                    vm.NudgeSelection(0, step);
                    e.Handled = true;
                    return;
                case Key.Enter:
                case Key.Escape:
                    vm.CommitFloating();
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case Key.Left:
                vm.PreviousFrame();
                e.Handled = true;
                break;
            case Key.Right:
                vm.NextFrame();
                e.Handled = true;
                break;
            case Key.Space when vm.Tool != CreatorTool.Text:
                vm.PlayCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnBoardTextInput(object sender, TextCompositionEventArgs e)
    {
        CreatorViewModel? vm = Vm;
        if (vm is null) return;

        foreach (char character in e.Text)
        {
            if (character is >= ' ' and <= '~') vm.TypeCharacter(character);
        }

        e.Handled = true;
    }

    private void OnBoardKeyDown(object sender, KeyEventArgs e)
    {
        CreatorViewModel? vm = Vm;
        if (vm is null) return;

        switch (e.Key)
        {
            case Key.Back:
                vm.Backspace();
                e.Handled = true;
                break;
            case Key.Enter:
                vm.NewTextLine();
                e.Handled = true;
                break;
            case Key.Escape:
                vm.EndText();
                Board.Focus();
                e.Handled = true;
                break;
            case Key.Z when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                vm.Undo();
                e.Handled = true;
                break;
            case Key.Y when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                vm.Redo();
                e.Handled = true;
                break;
        }
    }
}
