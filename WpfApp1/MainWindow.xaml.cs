using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace FileAnalyzer
{
    public partial class MainWindow : Window
    {
        private CancellationTokenSource _cancellationTokenSource;
        private Statistics _statistics;
        private List<FileResult> _fileResults;
        private object _logLock = new object();

        public MainWindow()
        {
            InitializeComponent();
            _statistics = new Statistics();
            _fileResults = new List<FileResult>();
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog();
            dialog.Title = "Виберіть папку (виберіть будь-який файл у потрібній папці)";
            dialog.ValidateNames = false;
            dialog.CheckFileExists = false;
            dialog.CheckPathExists = true;
            dialog.FileName = "Виберіть цю папку";

            if (dialog.ShowDialog() == true)
            {
                string folder = Path.GetDirectoryName(dialog.FileName);
                txtDirectory.Text = folder;
                AddLog($"Вибрано директорію: {folder}");
            }
        }

        private async void BtnAnalyze_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtDirectory.Text) || !Directory.Exists(txtDirectory.Text))
            {
                MessageBox.Show("Виберіть коректну директорію!", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var files = Directory.GetFiles(txtDirectory.Text, "*.txt");

            if (files.Length == 0)
            {
                MessageBox.Show("Текстові файли (.txt) не знайдено!", "Попередження",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _statistics.Reset();
            _fileResults.Clear();
            lstResults.Items.Clear();

            btnAnalyze.IsEnabled = false;
            btnCancel.IsEnabled = true;

            _cancellationTokenSource = new CancellationTokenSource();

            AddLog($"Знайдено {files.Length} текстових файлів");
            AddLog("Розпочато аналіз...");

            try
            {
                await AnalyzeFilesAsync(files, _cancellationTokenSource.Token);

                UpdateUIResults();
                AddLog(" Аналіз завершено успішно!");

                MessageBox.Show($"Аналіз завершено!\n\n" +
                    $" Слів: {_statistics.GetWords()}\n" +
                    $" Рядків: {_statistics.GetLines()}\n" +
                    $" Розділових знаків: {_statistics.GetPunctuation()}",
                    "Результати", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (OperationCanceledException)
            {
                AddLog(" Аналіз скасовано користувачем");
                MessageBox.Show("Аналіз скасовано!", "Інформація",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AddLog($" ПОМИЛКА: {ex.Message}");
                MessageBox.Show($"Помилка: {ex.Message}", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                btnAnalyze.IsEnabled = true;
                btnCancel.IsEnabled = false;
                _cancellationTokenSource?.Dispose();
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            _cancellationTokenSource?.Cancel();
            btnCancel.IsEnabled = false;
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            _statistics.Reset();
            _fileResults.Clear();
            lstResults.Items.Clear();
            lstLog.Items.Clear();

            txtTotalWords.Text = "0";
            txtTotalLines.Text = "0";
            txtTotalPunctuation.Text = "0";

            AddLog("Очищено всі результати");
        }

        private async Task AnalyzeFilesAsync(string[] files, CancellationToken cancellationToken)
        {
            var tasks = new List<Task>();

            foreach (var file in files)
            {
                tasks.Add(Task.Run(() => AnalyzeFile(file, cancellationToken), cancellationToken));
            }

            await Task.WhenAll(tasks);
        }

        private void AnalyzeFile(string filePath, CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                AddLog($"Аналіз файлу: {Path.GetFileName(filePath)}");

                string content = File.ReadAllText(filePath, Encoding.UTF8);

                int lines = content.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Length;

                int words = CountWords(content);

                int punctuation = CountPunctuation(content);

                AddFileResult(filePath, words, lines, punctuation);

                _statistics.AddWords(words);
                _statistics.AddLines(lines);
                _statistics.AddPunctuation(punctuation);

                AddLog($" {Path.GetFileName(filePath)}: слів={words}, рядків={lines}, розділових знаків={punctuation}");

                Dispatcher.Invoke(() => UpdateUIResults());
            }
            catch (Exception ex)
            {
                AddLog($" Помилка при аналізі {Path.GetFileName(filePath)}: {ex.Message}");
            }
        }

        private int CountWords(string text)
        {
            string cleanText = Regex.Replace(text, @"[^\w\s']", " ");
            string[] words = cleanText.Split(new[] { ' ', '\n', '\r', '\t' },
                StringSplitOptions.RemoveEmptyEntries);
            return words.Length;
        }

        private int CountPunctuation(string text)
        {
            string punctuationPattern = @"[.,;:–—‒…!?\"",'""''«»\(\)\{\}\[\]<>/]";
            return Regex.Matches(text, punctuationPattern).Count;
        }

        private void AddFileResult(string filePath, int words, int lines, int punctuation)
        {
            Monitor.Enter(_fileResults);
            try
            {
                var result = new FileResult
                {
                    FileName = Path.GetFileName(filePath),
                    Words = words,
                    Lines = lines,
                    Punctuation = punctuation,
                    Status = " Готово",
                    StatusColor = Brushes.Green
                };
                _fileResults.Add(result);

                Dispatcher.Invoke(() =>
                {
                    lstResults.Items.Add(result);
                    lstResults.ScrollIntoView(result);
                });
            }
            finally
            {
                Monitor.Exit(_fileResults);
            }
        }

        private void UpdateUIResults()
        {
            txtTotalWords.Text = _statistics.GetWords().ToString();
            txtTotalLines.Text = _statistics.GetLines().ToString();
            txtTotalPunctuation.Text = _statistics.GetPunctuation().ToString();
        }

        private void AddLog(string message)
        {
            lock (_logLock)
            {
                Dispatcher.Invoke(() =>
                {
                    lstLog.Items.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {message}");
                    if (lstLog.Items.Count > 100)
                        lstLog.Items.RemoveAt(lstLog.Items.Count - 1);
                });
            }
        }
    }

    public class Statistics
    {
        private long _totalWords;
        private long _totalLines;
        private long _totalPunctuation;

        public void AddWords(int count)
        {
            Interlocked.Add(ref _totalWords, count);
        }

        public void AddLines(int count)
        {
            Interlocked.Add(ref _totalLines, count);
        }

        public void AddPunctuation(int count)
        {
            Interlocked.Add(ref _totalPunctuation, count);
        }

        public long GetWords()
        {
            return Interlocked.Read(ref _totalWords);
        }

        public long GetLines()
        {
            return Interlocked.Read(ref _totalLines);
        }

        public long GetPunctuation()
        {
            return Interlocked.Read(ref _totalPunctuation);
        }

        public void Reset()
        {
            Interlocked.Exchange(ref _totalWords, 0);
            Interlocked.Exchange(ref _totalLines, 0);
            Interlocked.Exchange(ref _totalPunctuation, 0);
        }
    }

    public class FileResult
    {
        public string FileName { get; set; }
        public int Words { get; set; }
        public int Lines { get; set; }
        public int Punctuation { get; set; }
        public string Status { get; set; }
        public Brush StatusColor { get; set; }
    }
}