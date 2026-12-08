using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Input;
using Wayfarer.Models;
using Wayfarer.Services;
using Wayfarer.ViewModels;
using Windows.UI.Core;

namespace Wayfarer.Views;

/// <summary>App shell: TitleBar with search on top, NavigationView with the content frame below.</summary>
public sealed partial class MainPage : Page
{
    private string? _launchArguments;
    private readonly NavigationService _navigation = (NavigationService)App.GetService<INavigationService>();
    private IBackNavigable? _backNavigablePage;
    private bool _isSystemBackHooked;

    public MainPage()
    {
        InitializeComponent();

        _navigation.Attach(ContentFrame);
        _navigation.Navigated += OnNavigated;
        Loaded += OnLoaded;
        Unloaded += (_, _) => HookSystemBack(false);
    }

    public ShellViewModel ViewModel { get; } = App.GetService<ShellViewModel>();

    // A page name ("Gallery") opens that page first.
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _launchArguments = (e.Parameter as string)?.Trim();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (App.IsDesktop && App.MainWindow is { } window)
        {
            window.ExtendsContentIntoTitleBar = true;
            window.SetTitleBar(AppTitleBar);

            // Tall caption area, since the title bar hosts a search box.
            window.AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        }

        if (_navigation.CurrentPage is null)
        {
            _navigation.Navigate(Enum.TryParse(_launchArguments, ignoreCase: true, out AppPage page) ? page : AppPage.Home);
        }
    }

    private bool CanGoBack => _backNavigablePage?.CanGoBack == true || _navigation.CanGoBack;

    private void OnNavigated(object? sender, AppPage page)
    {
        if (_backNavigablePage is not null)
        {
            _backNavigablePage.CanGoBackChanged -= OnPageCanGoBackChanged;
        }

        _backNavigablePage = ContentFrame.Content as IBackNavigable;
        if (_backNavigablePage is not null)
        {
            _backNavigablePage.CanGoBackChanged += OnPageCanGoBackChanged;
        }

        UpdateBackState();
        RepaintContentArea();

        object? item = page == AppPage.Settings
            ? NavView.SettingsItem
            : NavView.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == page.ToString());
        if (!ReferenceEquals(NavView.SelectedItem, item))
        {
            NavView.SelectedItem = item;
        }
    }

    // Uno 7.0 dev builds can leave a scrolled page's pixels behind after navigating away (stale damage
    // region). Swapping the frame's background damages the whole content area, which clears them.
    private void RepaintContentArea()
    {
#if HAS_UNO
        ContentFrame.Background = ContentFrame.Background is null ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(1, 0, 0, 0)) : null;
#endif
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            _navigation.Navigate(AppPage.Settings);
        }
        else if (args.SelectedItem is NavigationViewItem { Tag: string tag } && Enum.TryParse(tag, out AppPage page))
        {
            _navigation.Navigate(page);
        }
    }

    private void OnPageCanGoBackChanged(object? sender, EventArgs e) => UpdateBackState();

    private void UpdateBackState()
    {
        AppTitleBar.IsBackButtonEnabled = CanGoBack;
        HookSystemBack(CanGoBack);
    }

    // Android's system Back. Android 16+ consumes Back whenever BackRequested has a handler,
    // so only listen while there is somewhere to go; otherwise Back leaves the app.
    private void HookSystemBack(bool hook)
    {
        if (hook == _isSystemBackHooked || !OperatingSystem.IsAndroid())
        {
            return;
        }

        _isSystemBackHooked = hook;
        SystemNavigationManager navigationManager = SystemNavigationManager.GetForCurrentView();
        if (hook)
        {
            navigationManager.BackRequested += OnSystemBackRequested;
        }
        else
        {
            navigationManager.BackRequested -= OnSystemBackRequested;
        }
    }

    private void OnSystemBackRequested(object? sender, BackRequestedEventArgs e) => e.Handled = GoBack();

    private bool GoBack()
    {
        if (_backNavigablePage?.CanGoBack == true)
        {
            _backNavigablePage.GoBack();
            return true;
        }

        return _navigation.GoBack();
    }

    private void OnBackRequested(TitleBar sender, object args) => GoBack();

    private void OnPaneToggleRequested(TitleBar sender, object args) => NavView.IsPaneOpen = !NavView.IsPaneOpen;

    private async void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput
            && await ViewModel.GetSuggestionsAsync(sender.Text) is { } suggestions)
        {
            sender.ItemsSource = suggestions;
        }
    }

    private async void OnSearchQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        await ViewModel.OpenSearchResultAsync(args.ChosenSuggestion as SearchResult, args.QueryText);
        sender.Text = "";
        sender.ItemsSource = null;
    }

    private void OnSearchAcceleratorInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = SearchBox.Focus(FocusState.Keyboard);
    }
}
