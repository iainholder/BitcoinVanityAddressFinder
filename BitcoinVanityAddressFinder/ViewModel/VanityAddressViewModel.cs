using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using BitcoinVanityAddressFinder.Annotations;
using Vanity.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Windows.Threading;
using NBitcoin;

namespace BitcoinVanityAddressFinder.ViewModel
{
    public enum SearchMode
    {
        String,
        Dictionary
    }

    public sealed class VanityAddressViewModel : ObservableObject, IDataErrorInfo
    {
        private SearchPlan _plan;

        private CancellationTokenSource _cancellationTokenSource;
        private bool _isSearching;

        public VanityAddressViewModel()
        {
            SearchCommand = new RelayCommand(Search, CanExecuteSearch);
            CancelCommand = new RelayCommand(Cancel, CanCancel);

            VanityText = "";
            IsCaseSensitive = true;

            ModeComboBoxItems = [SearchMode.String, SearchMode.Dictionary];
            ModeComboBoxSelectedItem = SearchMode.String;

            DictionaryLengthComboBoxSelectedItem = 3;

            NetworkComboBoxItems = [Network.Main, Network.TestNet, Network.RegTest];
            NetworkComboBoxSelectedItem = Network.Main;

            CoreComboBoxItems = Enumerable.Range(1, Environment.ProcessorCount);
            CoreComboBoxSelectedItem = Math.Max(1, Environment.ProcessorCount - 1);
        }

        [UsedImplicitly]
        public IEnumerable<int> DictionaryLengthComboBoxItems => Enumerable.Range(3, SearchPlan.MaxWordLength(!IsCaseSensitive) - 2);

        [UsedImplicitly]
        public int DictionaryLengthComboBoxSelectedItem
        {
            get;
            set
            {
                if (!SetProperty(ref field, value)) return;
                RefreshPlan();
            }
        }

        [UsedImplicitly]
        public IEnumerable<SearchMode> ModeComboBoxItems { get; set; }

        [UsedImplicitly]
        public SearchMode ModeComboBoxSelectedItem
        {
            get;
            set
            {
                SetProperty(ref field, value);
                OnPropertyChanged(nameof(IsStringSearchMode));
                RefreshPlan();
            }
        }

        [UsedImplicitly]
        public bool IsStringSearchMode => ModeComboBoxSelectedItem == SearchMode.String;

        [UsedImplicitly]
        public IEnumerable<Network> NetworkComboBoxItems { get; set; }

        [UsedImplicitly]
        public Network NetworkComboBoxSelectedItem
        {
            get;
            set
            {
                if (!SetProperty(ref field, value)) return;
                RefreshPlan();
            }
        }

        [UsedImplicitly]
        public IEnumerable<int> CoreComboBoxItems { get; set; }

        [UsedImplicitly]
        public int CoreComboBoxSelectedItem
        {
            get;
            set
            {
                if (Environment.ProcessorCount > 1 && value == Environment.ProcessorCount)
                {
                    if (MessageBox.Show($"You should leave one core for Windows and other running processes.{Environment.NewLine}" +
                                        $"If you are sure you want to use all your CPU cores and understand the implications, press OK. Otherwise press Cancel to default to {Environment.ProcessorCount - 1}.", "Cores",
                            MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.Cancel)
                    {
                        field = Environment.ProcessorCount - 1;
                    }
                    else
                    {
                        field = value;
                    }
                }
                else
                {
                    field = value;
                }

                OnPropertyChanged();
            }
        }

        [UsedImplicitly]
        public RelayCommand SearchCommand { get; set; }

        [UsedImplicitly]
        public RelayCommand CancelCommand { get; set; }

        [UsedImplicitly]
        public string VanityText
        {
            get;
            set
            {
                if (SetProperty(ref field, value.Replace(" ", ""))) RefreshPlan();
            }
        }

        [UsedImplicitly]
        public string Address
        {
            get;
            set => SetProperty(ref field, value);
        }

        [UsedImplicitly]
        public bool IsSearching
        {
            get => _isSearching;
            set
            {
                SetProperty(ref _isSearching, value);
                SearchCommand.NotifyCanExecuteChanged();
                CancelCommand.NotifyCanExecuteChanged();
            }
        }

        [UsedImplicitly]
        public string PrivateKey
        {
            get;
            set => SetProperty(ref field, value);
        }

        [UsedImplicitly]
        public bool IsCaseSensitive
        {
            get;
            set
            {
                if (!SetProperty(ref field, value)) return;
                int max = SearchPlan.MaxWordLength(!value);
                if (DictionaryLengthComboBoxSelectedItem > max) DictionaryLengthComboBoxSelectedItem = max;
                OnPropertyChanged(nameof(DictionaryLengthComboBoxItems));
                RefreshPlan();
            }
        }

        [UsedImplicitly]
        public bool IsStartsWith
        {
            get;
            set
            {
                if (!SetProperty(ref field, value)) return;
                RefreshPlan();
            }
        }

        [UsedImplicitly]
        public bool IsEndsWith
        {
            get;
            set
            {
                if (!SetProperty(ref field, value)) return;
                RefreshPlan();
            }
        }

        [UsedImplicitly]
        public bool IsBeep
        {
            get;
            set => SetProperty(ref field, value);
        }

        [UsedImplicitly]
        public string StatusText
        {
            get;
            set => SetProperty(ref field, value);
        }

        [UsedImplicitly]
        public long AttemptCount
        {
            get;
            set => SetProperty(ref field, value);
        }

        public string SearchDetails
        {
            get;
            set => SetProperty(ref field, value);
        }

        public string Error { get; private set; } = "";
        public string this[string columnName] => columnName == nameof(VanityText) && IsStringSearchMode ? Error : "";

        private void RefreshPlan()
        {
            if (NetworkComboBoxSelectedItem == null) return;
            _plan = null;
            Error = "";
            if (IsStringSearchMode && VanityText.Length == 0)
            {
                SearchDetails = $"Enter 1–{SearchPlan.MaxTextLength} Base58 characters.";
                SearchCommand.NotifyCanExecuteChanged();
                return;
            }
            try
            {
                _plan = new SearchPlan(NetworkComboBoxSelectedItem, IsStringSearchMode ? VanityText : null,
                    DictionaryLengthComboBoxSelectedItem, !IsCaseSensitive, IsStartsWith, IsEndsWith);
            }
            catch (ArgumentException error)
            {
                Error = error.Message;
            }
            SearchDetails = _plan?.Summary ?? Error;
            OnPropertyChanged(nameof(VanityText));
            SearchCommand.NotifyCanExecuteChanged();
        }

        private bool CanExecuteSearch() => _plan != null && !IsSearching;

        private void Cancel() => _cancellationTokenSource?.Cancel();

        private bool CanCancel() => IsSearching;

        private async void Search()
        {
            var plan = _plan;
            if (plan == null || IsSearching) return;
            int threads = CoreComboBoxSelectedItem;
            var search = new VanitySearch(plan);
            using var cancellation = new CancellationTokenSource();
            _cancellationTokenSource = cancellation;
            Address = PrivateKey = "";
            IsSearching = true;
            AttemptCount = 0;
            StatusText = $"Searching with {threads} worker(s)…";
            SearchDetails = plan.Summary;
            var stopwatch = Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                AttemptCount = search.Attempts;
                double rate = AttemptCount / stopwatch.Elapsed.TotalSeconds;
                StatusText = $"[{stopwatch.Elapsed:g}]  {rate:N0} keys/s";
                SearchDetails = $"{plan.Summary}  {plan.Estimate(rate)}".Trim();
            };
            timer.Start();
            try
            {
                using var key = await Task.Run(() => search.Run(threads, cancellation.Token));
                Address = key.PubKey.GetAddress(ScriptPubKeyType.Legacy, plan.Network).ToString();
                PrivateKey = key.GetWif(plan.Network).ToString();
                StatusText = $"Completed in {stopwatch.Elapsed:g} at {search.Attempts / stopwatch.Elapsed.TotalSeconds:N0} keys/s";
                if (IsBeep) Console.Beep(808, 303);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                StatusText = "Search cancelled";
            }
            catch (Exception)
            {
                StatusText = "Search failed. No result available.";
            }
            finally
            {
                timer.Stop();
                AttemptCount = search.Attempts;
                SearchDetails = plan.Summary;
                _cancellationTokenSource = null;
                IsSearching = false;
            }
        }
    }
}
