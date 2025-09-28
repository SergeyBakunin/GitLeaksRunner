using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GitleaksRunner
{
    public class MainForm : Form
    {
        // === Верхняя панель и адаптивная сетка ===
        private Panel panelTop;
        private TableLayoutPanel tlp;

        // Поля ввода
        private TextBox txtSource, txtConfig, txtOutputDir, txtCustomArgs;

        // Кнопки
        private Button btnBrowseSource, btnBrowseConfig, btnBrowseOutput;
        private Button btnRun, btnCancel, btnOpenReport, btnExportSummary, btnToggleHelp;

        // Флаги
        private CheckBox chkNoGit, chkVerbose, chkExitCodeZero, chkNoBanner, chkFollowSymlinks, chkRedact;
        private ComboBox cmbReportFormat;

        // Архивы
        private CheckBox chkScanArchives;
        private NumericUpDown numArchiveDepth, numDecodeDepth;
        private Label lblArchiveDepth, lblDecodeDepth;

        // Источник: файл/папка
        private RadioButton rbSourceFile, rbSourceFolder;

        // Подсказки
        private ToolTip toolTip;

        // Панель справки
        private Panel panelHelp;

        // Логи, фильтр и таблицы
        private RichTextBox rtbLog;
        private TextBox txtFilter;
        private DataGridView dgvSummary;
        private DataGridView dgvFindings;

        // Статус-строка
        private StatusStrip statusStrip;
        private ToolStripStatusLabel lblStatus;
        private ToolStripProgressBar progress;

        // Служебные поля
        private string? _lastReportPath;
        private Process? _currentProcess;

        // Сохранение состояния
        private AppState _state = new();

        // Храним последнюю выборку для фильтра
        private List<FindingRow> _findings = new();

        public MainForm()
        {
            Text = "GitLeaks Desktop Runner";
            Width = 1280;
            Height = 880;
            StartPosition = FormStartPosition.CenterScreen;

            toolTip = new ToolTip
            {
                AutoPopDelay = 20000,
                InitialDelay = 600,
                ReshowDelay = 200,
                ShowAlways = true
            };

            // ===== Верхняя панель с адаптивной сеткой =====
            panelTop = new Panel { Dock = DockStyle.Top, Height = 300 };
            Controls.Add(panelTop);

            tlp = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 7, // добавили ещё строку под опции архивов
                AutoSize = false,
                Padding = new Padding(10, 10, 10, 0)
            };
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));         // Label
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));    // TextBox / центр
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));         // Правый блок
            for (int i = 0; i < tlp.RowCount; i++)
                tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            panelTop.Controls.Add(tlp);

            // === Источник ===
            var lblSource = new Label { Text = "Источник:", AutoSize = true, Anchor = AnchorStyles.Left };
            txtSource = new TextBox { Dock = DockStyle.Fill };
            btnBrowseSource = new Button { Text = "Обзор файла..." };
            btnBrowseSource.Click += (_, __) => BrowseSource();

            rbSourceFile = new RadioButton { Text = "Файл/архив", Checked = true, AutoSize = true };
            rbSourceFolder = new RadioButton { Text = "Папка", AutoSize = true };
            rbSourceFile.CheckedChanged += (_, __) => { btnBrowseSource.Text = "Обзор файла..."; UpdateArchiveControlsEnabled(); };
            rbSourceFolder.CheckedChanged += (_, __) => { btnBrowseSource.Text = "Обзор папки..."; UpdateArchiveControlsEnabled(); };
            toolTip.SetToolTip(rbSourceFile, "Открывает проводник выбора файла/архива (.zip/.tar.gz/.tgz и т.п.)");
            toolTip.SetToolTip(rbSourceFolder, "Открывает проводник выбора папки.");

            var flpSourceRight = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            flpSourceRight.Controls.Add(btnBrowseSource);
            flpSourceRight.Controls.Add(rbSourceFile);
            flpSourceRight.Controls.Add(rbSourceFolder);

            tlp.Controls.Add(lblSource, 0, 0);
            tlp.Controls.Add(txtSource, 1, 0);
            tlp.Controls.Add(flpSourceRight, 2, 0);

            // === Config TOML ===
            var lblConfig = new Label { Text = "Config TOML:", AutoSize = true, Anchor = AnchorStyles.Left };
            txtConfig = new TextBox { Dock = DockStyle.Fill };
            btnBrowseConfig = new Button { Text = "Обзор..." };
            btnBrowseConfig.Click += (_, __) => BrowseFileToml();

            var flpConfigRight = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            flpConfigRight.Controls.Add(btnBrowseConfig);

            tlp.Controls.Add(lblConfig, 0, 1);
            tlp.Controls.Add(txtConfig, 1, 1);
            tlp.Controls.Add(flpConfigRight, 2, 1);

            // === Папка отчёта ===
            var lblOutput = new Label { Text = "Папка отчёта:", AutoSize = true, Anchor = AnchorStyles.Left };
            txtOutputDir = new TextBox { Dock = DockStyle.Fill };
            btnBrowseOutput = new Button { Text = "Обзор..." };
            btnBrowseOutput.Click += (_, __) => BrowseFolder();

            var flpOutputRight = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            flpOutputRight.Controls.Add(btnBrowseOutput);

            tlp.Controls.Add(lblOutput, 0, 2);
            tlp.Controls.Add(txtOutputDir, 1, 2);
            tlp.Controls.Add(flpOutputRight, 2, 2);

            // === Формат + флаги ===
            var lblFormat = new Label { Text = "Формат отчёта:", AutoSize = true, Anchor = AnchorStyles.Left };
            cmbReportFormat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Anchor = AnchorStyles.Left };
            cmbReportFormat.Items.AddRange(new[] { "json", "csv", "sarif" });
            cmbReportFormat.SelectedIndex = 0;

            chkNoGit = new CheckBox { Text = "--no-git", Checked = true, AutoSize = true };
            chkVerbose = new CheckBox { Text = "--verbose", Checked = true, AutoSize = true };
            chkExitCodeZero = new CheckBox { Text = "--exit-code 0", Checked = true, AutoSize = true };
            chkNoBanner = new CheckBox { Text = "--no-banner", AutoSize = true };
            chkFollowSymlinks = new CheckBox { Text = "--follow-symlinks", AutoSize = true };
            chkRedact = new CheckBox { Text = "--redact", AutoSize = true };

            toolTip.SetToolTip(chkNoGit, "--no-git: сканировать как FS, не как git-репозиторий.");
            toolTip.SetToolTip(chkVerbose, "--verbose: подробные логи.");
            toolTip.SetToolTip(chkExitCodeZero, "--exit-code 0: код выхода 0 даже при находках.");
            toolTip.SetToolTip(chkNoBanner, "--no-banner: скрыть стартовый баннер.");
            toolTip.SetToolTip(chkFollowSymlinks, "--follow-symlinks: переходить по симлинкам.");
            toolTip.SetToolTip(chkRedact, "--redact: маскировать секреты.");
            toolTip.SetToolTip(cmbReportFormat, "JSON — парсится в таблицу; CSV/SARIF — файлы отчёта.");

            var flpFlags = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Anchor = AnchorStyles.Left | AnchorStyles.Top };
            flpFlags.Controls.Add(cmbReportFormat);
            flpFlags.Controls.Add(chkNoGit);
            flpFlags.Controls.Add(chkVerbose);
            flpFlags.Controls.Add(chkExitCodeZero);
            flpFlags.Controls.Add(chkNoBanner);
            flpFlags.Controls.Add(chkFollowSymlinks);
            flpFlags.Controls.Add(chkRedact);

            tlp.Controls.Add(lblFormat, 0, 3);
            tlp.Controls.Add(flpFlags, 1, 3);

            // === Архивы (новое) ===
            var lblArchives = new Label { Text = "Архивы:", AutoSize = true, Anchor = AnchorStyles.Left };
            chkScanArchives = new CheckBox { Text = "Сканировать архивы", AutoSize = true, Checked = true };
            lblArchiveDepth = new Label { Text = "Max depth:", AutoSize = true };
            numArchiveDepth = new NumericUpDown { Minimum = 1, Maximum = 10, Value = 2, Width = 60 };
            lblDecodeDepth = new Label { Text = "Decode depth:", AutoSize = true };
            numDecodeDepth = new NumericUpDown { Minimum = 0, Maximum = 10, Value = 0, Width = 60 };

            toolTip.SetToolTip(chkScanArchives, "Включает распаковку и анализ содержимого zip/tar.* и т.п.");
            toolTip.SetToolTip(numArchiveDepth, "Глубина прохода по вложенным архивам (--max-archive-depth). 1—первый уровень.");
            toolTip.SetToolTip(numDecodeDepth, "Глубина декодирования текстовых «обёрток» (--max-decode-depth). 0 — выключено.");

            chkScanArchives.CheckedChanged += (_, __) => UpdateArchiveControlsEnabled();

            var flpArchives = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Top
            };
            flpArchives.Controls.Add(chkScanArchives);
            flpArchives.Controls.Add(lblArchiveDepth);
            flpArchives.Controls.Add(numArchiveDepth);
            flpArchives.Controls.Add(lblDecodeDepth);
            flpArchives.Controls.Add(numDecodeDepth);

            tlp.Controls.Add(lblArchives, 0, 4);
            tlp.Controls.Add(flpArchives, 1, 4);

            // === Доп. аргументы ===
            var lblArgs = new Label { Text = "Доп. аргументы:", AutoSize = true, Anchor = AnchorStyles.Left };
            txtCustomArgs = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "--exclude-forks --max-target-megabytes 1024 ..." };
            toolTip.SetToolTip(txtCustomArgs, "Произвольные флаги, например: --exclude-forks --max-target-megabytes 1024 --no-git-fs");

            tlp.Controls.Add(lblArgs, 0, 5);
            tlp.Controls.Add(txtCustomArgs, 1, 5);

            // === Кнопки ===
            btnRun = new Button { Text = "Запустить анализ", AutoSize = true };
            btnRun.Click += async (_, __) => await RunScanAsync();

            btnCancel = new Button { Text = "Отмена", AutoSize = true, Enabled = false };
            btnCancel.Click += (_, __) => CancelScan();

            btnOpenReport = new Button { Text = "Открыть последний отчёт", AutoSize = true, Enabled = false };
            btnOpenReport.Click += (_, __) =>
            {
                if (!string.IsNullOrWhiteSpace(_lastReportPath) && File.Exists(_lastReportPath))
                    Process.Start(new ProcessStartInfo { FileName = _lastReportPath!, UseShellExecute = true });
                else
                    MessageBox.Show("Отчёт не найден.", "GitLeaks", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            btnExportSummary = new Button { Text = "Экспорт сводки CSV", AutoSize = true, Enabled = false };
            btnExportSummary.Click += (_, __) => ExportSummaryCsv();

            btnToggleHelp = new Button { Text = "Справка по флагам ▸", AutoSize = true };
            btnToggleHelp.Click += (_, __) => ToggleHelpPanel();

            var flpButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Anchor = AnchorStyles.Left | AnchorStyles.Top };
            flpButtons.Controls.AddRange(new Control[] { btnRun, btnCancel, btnOpenReport, btnExportSummary, btnToggleHelp });

            tlp.Controls.Add(new Label { AutoSize = true }, 0, 6);
            tlp.Controls.Add(flpButtons, 1, 6);

            // ===== Панель справки =====
            panelHelp = new Panel { Dock = DockStyle.Top, Height = 110, BorderStyle = BorderStyle.FixedSingle, Visible = false };
            var rtbHelp = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = SystemColors.Control,
                Text =
@"--no-git         Сканировать как файловую систему, а не как git-репозиторий.
--verbose        Подробные логи.
--exit-code 0    Всегда код выхода 0 (не «ронять» пайплайн/скрипт при находках).
--no-banner      Скрыть стартовый баннер.
--follow-symlinksСледовать симлинкам при обходе.
--redact         Маскировать найденные секреты в логе/отчёте.

Архивы:
--max-archive-depth <N>  Глубина вложенных архивов (включает сканирование архивов).
--max-decode-depth <N>   Глубина декодирования контента (0 — выкл.).

--report-format  Формат отчёта: json | csv | sarif.
--report-path    Путь к итоговому отчёту.
--config         TOML-конфигурация правил/исключений.

Примеры доп. аргументов:
--max-target-megabytes 1024
--exclude-forks
--no-git-fs
"
            };
            panelHelp.Controls.Add(rtbHelp);
            Controls.Add(panelHelp);
            Controls.SetChildIndex(panelHelp, 1);

            // ===== Лог, Фильтр, Сводка, Основная таблица =====
            rtbLog = new RichTextBox { Dock = DockStyle.Top, Height = 170, ReadOnly = true, WordWrap = false, DetectUrls = true };
            txtFilter = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Фильтр по RuleID/File/Offender/Description..." };
            txtFilter.TextChanged += (_, __) => ApplyFilter();

            dgvSummary = new DataGridView
            {
                Dock = DockStyle.Top,
                Height = 130,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AutoGenerateColumns = false
            };
            dgvSummary.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RuleID", DataPropertyName = "RuleID", Width = 220 });
            dgvSummary.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Count", DataPropertyName = "Count", Width = 80 });

            dgvFindings = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AutoGenerateColumns = false
            };
            dgvFindings.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "RuleID", DataPropertyName = "RuleID", Width = 180 });
            dgvFindings.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "File", DataPropertyName = "File", Width = 380 });
            dgvFindings.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Line", DataPropertyName = "Line", Width = 60 });
            dgvFindings.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Offender", DataPropertyName = "Offender", Width = 240 });
            dgvFindings.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Commit", DataPropertyName = "Commit", Width = 160 });
            dgvFindings.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Description", DataPropertyName = "Description", Width = 340 });

            dgvFindings.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenFileFromRow(e.RowIndex); };

            Controls.Add(dgvFindings);
            Controls.Add(dgvSummary);
            Controls.Add(txtFilter);
            Controls.Add(rtbLog);

            // ===== Статус-строка =====
            statusStrip = new StatusStrip();
            lblStatus = new ToolStripStatusLabel("Готово");
            progress = new ToolStripProgressBar { Style = ProgressBarStyle.Blocks, Visible = false };
            statusStrip.Items.Add(lblStatus);
            statusStrip.Items.Add(new ToolStripStatusLabel { Spring = true });
            statusStrip.Items.Add(progress);
            Controls.Add(statusStrip);

            // Загрузка/сохранение состояния
            Load += (_, __) => { LoadStateSafe(); UpdateArchiveControlsEnabled(); };
            FormClosing += (_, __) => SaveStateSafe();
        }

        // ===== Панель справки =====
        private void ToggleHelpPanel()
        {
            panelHelp.Visible = !panelHelp.Visible;
            btnToggleHelp.Text = panelHelp.Visible ? "Справка по флагам ▾" : "Справка по флагам ▸";
        }

        private bool IsSourceFolderMode() => rbSourceFolder.Checked;

        private void UpdateArchiveControlsEnabled()
        {
            bool enabled = chkScanArchives.Checked; // скан архивов может быть уместен и для папок (вложенные архивы)
            lblArchiveDepth.Enabled = enabled;
            numArchiveDepth.Enabled = enabled;
            lblDecodeDepth.Enabled = enabled;
            numDecodeDepth.Enabled = enabled;
        }

        // ===== Диалоги выбора =====
        private void BrowseSource()
        {
            if (IsSourceFolderMode())
            {
                using var fbd = new FolderBrowserDialog { Description = "Выбери папку для анализа" };
                if (fbd.ShowDialog() == DialogResult.OK)
                    txtSource.Text = fbd.SelectedPath;
            }
            else
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Выбери файл или архив для анализа",
                    Filter = "Все файлы (*.*)|*.*|Архивы (*.zip;*.tar;*.tar.gz;*.tgz)|*.zip;*.tar;*.tar.gz;*.tgz",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (ofd.ShowDialog() == DialogResult.OK)
                    txtSource.Text = ofd.FileName;
            }
        }

        private void BrowseFileToml()
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Выбери TOML конфиг",
                Filter = "TOML (*.toml)|*.toml|Все файлы (*.*)|*.*"
            };
            if (ofd.ShowDialog() == DialogResult.OK)
                txtConfig.Text = ofd.FileName;
        }

        private void BrowseFolder()
        {
            using var fbd = new FolderBrowserDialog { Description = "Выбери папку для сохранения отчёта" };
            if (fbd.ShowDialog() == DialogResult.OK)
                txtOutputDir.Text = fbd.SelectedPath;
        }

        // ===== Путь к встроенному gitleaks.exe =====
        private string ResolveGitleaksPath()
        {
            var exeDir = AppContext.BaseDirectory;
            var path = Path.Combine(exeDir, "Assets", "gitleaks.exe");
            if (!File.Exists(path))
                throw new FileNotFoundException($"Не найден бинарь GitLeaks по пути: {path}");
            return path;
        }

        // ===== Формирование аргументов =====
        private string BuildArgs(out string reportPath)
        {
            var source = txtSource.Text.Trim();
            var config = txtConfig.Text.Trim();
            var outDir = txtOutputDir.Text.Trim();
            var reportFmt = cmbReportFormat.SelectedItem?.ToString() ?? "json";

            if (string.IsNullOrWhiteSpace(source))
                throw new InvalidOperationException("Заполни поле 'Источник'.");

            if (IsSourceFolderMode())
            {
                if (!Directory.Exists(source))
                    throw new InvalidOperationException("Режим 'Папка' выбран, но путь к папке не существует.");
            }
            else
            {
                if (!File.Exists(source))
                    throw new InvalidOperationException("Режим 'Файл/архив' выбран, но файл не существует.");
            }

            if (!Directory.Exists(outDir))
                throw new InvalidOperationException("Папка для отчёта не существует.");

            var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var ext = reportFmt.Equals("json", StringComparison.OrdinalIgnoreCase) ? "json" : reportFmt;
            var reportName = $"gitleaks_report_{ts}.{ext}";
            reportPath = Path.Combine(outDir, reportName);

            var args = new List<string>
            {
                "detect",
                $"--source \"{source}\"",
                $"--report-format {reportFmt}",
                $"--report-path \"{reportPath}\""
            };

            if (!string.IsNullOrWhiteSpace(config))
                args.Add($"--config \"{config}\"");

            if (chkNoGit.Checked) args.Add("--no-git");
            if (chkVerbose.Checked) args.Add("--verbose");
            if (chkExitCodeZero.Checked) args.Add("--exit-code 0");
            if (chkNoBanner.Checked) args.Add("--no-banner");
            if (chkFollowSymlinks.Checked) args.Add("--follow-symlinks");
            if (chkRedact.Checked) args.Add("--redact");

            // >>> Архивы
            if (chkScanArchives.Checked)
            {
                args.Add($"--max-archive-depth {numArchiveDepth.Value}");
                if (numDecodeDepth.Value > 0)
                    args.Add($"--max-decode-depth {numDecodeDepth.Value}");
            }

            var extra = txtCustomArgs.Text.Trim();
            if (!string.IsNullOrWhiteSpace(extra)) args.Add(extra);

            return string.Join(" ", args);
        }

        // ===== Запуск / Отмена =====
        private async Task RunScanAsync()
        {
            if (_currentProcess != null)
            {
                MessageBox.Show("Скан уже выполняется.", "GitLeaks", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            btnRun.Enabled = false;
            btnCancel.Enabled = true;
            btnOpenReport.Enabled = false;
            btnExportSummary.Enabled = false;
            dgvFindings.DataSource = null;
            dgvSummary.DataSource = null;
            rtbLog.Clear();
            txtFilter.Text = ""; // сброс фильтра перед новым запуском
            _lastReportPath = null;
            _findings.Clear();

            SetStatus("Выполняется скан...", running: true);

            try
            {
                var gitleaksPath = ResolveGitleaksPath();
                var args = BuildArgs(out var reportPath);

                AppendLog($"Режим источника: {(IsSourceFolderMode() ? "Папка" : "Файл/архив")}\n");
                AppendLog($"> {Path.GetFileName(gitleaksPath)} {args}\n\n");

                var (exitCode, _, _) = await ExecProcessAsyncWithCancel(gitleaksPath, args);

                if (File.Exists(reportPath))
                {
                    _lastReportPath = reportPath;
                    btnOpenReport.Enabled = true;
                    AppendLog($"Отчёт сохранён: {reportPath}\n");

                    if (reportPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var findings = await ParseGitleaksJsonAsync(reportPath);

                            _findings = findings;          // сохраним полную выборку
                            ApplyFilter();                 // отрисуем (с учётом фильтра, сейчас он пуст)
                            AppendLog($"Загружено находок: {findings.Count}\n");

                            var summary = findings
                                .GroupBy(f => string.IsNullOrWhiteSpace(f.RuleID) ? "(unknown)" : f.RuleID)
                                .Select(g => new RuleSummary { RuleID = g.Key, Count = g.Count() })
                                .OrderByDescending(s => s.Count)
                                .ToList();

                            dgvSummary.DataSource = summary;
                            btnExportSummary.Enabled = summary.Count > 0;
                        }
                        catch (Exception ex)
                        {
                            AppendLog($"Ошибка парсинга JSON отчёта: {ex.Message}\n");
                        }
                    }
                    else
                    {
                        AppendLog("Парсинг результатов поддержан только для JSON.\n");
                    }
                }
                else
                {
                    AppendLog("Внимание: файл отчёта не найден. Проверь параметры и логи.\n");
                }

                AppendLog($"Процесс завершён. ExitCode: {exitCode}\n");
                SetStatus("Готово", running: false);
            }
            catch (OperationCanceledException)
            {
                AppendLog("Сканирование отменено пользователем.\n");
                SetStatus("Отменено", running: false);
            }
            catch (Exception ex)
            {
                AppendLog("Ошибка: " + ex.Message + "\n");
                SetStatus("Ошибка", running: false);
            }
            finally
            {
                btnRun.Enabled = true;
                btnCancel.Enabled = false;
                _currentProcess?.Dispose();
                _currentProcess = null;

                SaveStateSafe();
            }
        }

        private void CancelScan()
        {
            try
            {
                if (_currentProcess != null && !_currentProcess.HasExited)
                {
                    _currentProcess.Kill(true);
                    AppendLog("Отправлен сигнал завершения процессу GitLeaks.\n");
                }
            }
            catch (Exception ex)
            {
                AppendLog("Не удалось отменить процесс: " + ex.Message + "\n");
            }
        }

        private async Task<(int exitCode, string stdout, string stderr)> ExecProcessAsyncWithCancel(string fileName, string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var tcs = new TaskCompletionSource<int>();

            _currentProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _currentProcess.OutputDataReceived += (_, e) => { if (e.Data != null) AppendLogThreadSafe(e.Data + "\n"); };
            _currentProcess.ErrorDataReceived += (_, e) => { if (e.Data != null) AppendLogThreadSafe(e.Data + "\n"); };
            _currentProcess.Exited += (_, __) => tcs.TrySetResult(_currentProcess!.ExitCode);

            if (!_currentProcess.Start())
                throw new InvalidOperationException("Не удалось запустить процесс GitLeaks.");

            _currentProcess.BeginOutputReadLine();
            _currentProcess.BeginErrorReadLine();

            var exitCode = await tcs.Task;
            return (exitCode, "", "");
        }

        // ===== Логи и статус =====
        private void AppendLogThreadSafe(string line)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLogThreadSafe), line);
                return;
            }
            rtbLog.AppendText(line);
            rtbLog.ScrollToCaret();
        }
        private void AppendLog(string text)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), text);
                return;
            }
            rtbLog.AppendText(text);
            rtbLog.ScrollToCaret();
        }

        private void SetStatus(string text, bool running)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string, bool>(SetStatus), text, running);
                return;
            }
            lblStatus.Text = text;
            progress.Visible = running;
            progress.Style = running ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
        }

        // ===== Парсинг JSON отчёта =====
        private async Task<List<FindingRow>> ParseGitleaksJsonAsync(string jsonPath)
        {
            using var fs = File.OpenRead(jsonPath);
            var doc = await JsonDocument.ParseAsync(fs);
            List<FindingRow> list = new();

            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("leaks", out var leaksEl) &&
                leaksEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in leaksEl.EnumerateArray())
                    list.Add(ParseOneFinding(el));
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in doc.RootElement.EnumerateArray())
                    list.Add(ParseOneFinding(el));
            }
            return list;
        }

        private static FindingRow ParseOneFinding(JsonElement el)
        {
            string GetStr(params string[] names)
            {
                foreach (var n in names)
                    if (el.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String)
                        return p.GetString() ?? "";
                return "";
            }
            int GetInt(params string[] names)
            {
                foreach (var n in names)
                    if (el.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var i))
                        return i;
                return 0;
            }

            return new FindingRow
            {
                RuleID = GetStr("RuleID", "Rule", "rule", "ruleID"),
                File = GetStr("File", "file", "Path", "path"),
                Line = GetInt("StartLine", "Line", "line", "startLine"),
                Offender = GetStr("Offender", "offender", "Secret", "secret"),
                Commit = GetStr("Commit", "commit", "commitSHA", "SHA"),
                Description = GetStr("Description", "description", "Title", "title")
            };
        }

        // ===== Фильтрация =====
        private void ApplyFilter()
        {
            var filter = (txtFilter.Text ?? "").Trim();
            if (_findings.Count == 0)
            {
                dgvFindings.DataSource = null;
                return;
            }

            if (string.IsNullOrEmpty(filter))
            {
                dgvFindings.DataSource = _findings.ToList();
                return;
            }

            var f = filter.ToLowerInvariant();
            var filtered = _findings.Where(x =>
                    (x.RuleID ?? "").ToLowerInvariant().Contains(f) ||
                    (x.File ?? "").ToLowerInvariant().Contains(f) ||
                    (x.Offender ?? "").ToLowerInvariant().Contains(f) ||
                    (x.Description ?? "").ToLowerInvariant().Contains(f)
                ).ToList();

            dgvFindings.DataSource = filtered;
        }

        // ===== Двойной клик: открыть файл =====
        private void OpenFileFromRow(int rowIndex)
        {
            if (rowIndex < 0) return;
            if (dgvFindings.Rows[rowIndex].DataBoundItem is not FindingRow fr) return;

            var path = fr.File;
            var line = fr.Line > 0 ? fr.Line : 1;

            if (string.IsNullOrWhiteSpace(path))
            {
                MessageBox.Show("Путь к файлу отсутствует в отчёте.", "GitLeaks", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Если путь относительный — попробуем привязать к источнику (если это папка)
            if (!Path.IsPathRooted(path) && IsSourceFolderMode())
            {
                var baseDir = txtSource.Text.Trim();
                try
                {
                    var combined = Path.GetFullPath(Path.Combine(baseDir, path));
                    if (File.Exists(combined)) path = combined;
                }
                catch { /* игнор */ }
            }

            if (!File.Exists(path))
            {
                MessageBox.Show("Файл не найден:\n" + path, "GitLeaks", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // 1) VS Code: code -g file:line
            if (TryStart("code", $"-g \"{path}\":{line}", useShell: true)) return;

            // 2) Notepad++: notepad++ -n line file
            if (TryStart("notepad++", $"-n{line} \"{path}\"", useShell: true)) return;

            // 3) Открыть по умолчанию
            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось открыть файл: " + ex.Message, "GitLeaks", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool TryStart(string exe, string args, bool useShell)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = useShell
                };
                return Process.Start(psi) != null;
            }
            catch { return false; }
        }

        // ===== Модели =====
        public class FindingRow
        {
            public string RuleID { get; set; } = "";
            public string File { get; set; } = "";
            public int Line { get; set; }
            public string Offender { get; set; } = "";
            public string Commit { get; set; } = "";
            public string Description { get; set; } = "";
        }

        public class RuleSummary
        {
            public string RuleID { get; set; } = "";
            public int Count { get; set; }
        }

        // ===== Экспорт сводки =====
        private void ExportSummaryCsv()
        {
            IEnumerable<RuleSummary> data;
            if (dgvSummary.DataSource is IEnumerable<RuleSummary> fromDs)
            {
                data = fromDs;
            }
            else
            {
                var list = new List<RuleSummary>();
                foreach (DataGridViewRow row in dgvSummary.Rows)
                    if (row.DataBoundItem is RuleSummary s) list.Add(s);
                data = list;
            }

            var sv = new SaveFileDialog
            {
                Title = "Сохранить сводку RuleID",
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"gitleaks_summary_{DateTime.Now:yyyyMMdd_HHmmss}.csv",
                OverwritePrompt = true
            };
            if (sv.ShowDialog() != DialogResult.OK) return;

            var sb = new StringBuilder();
            sb.AppendLine("RuleID,Count");
            foreach (var s in data)
            {
                var rule = (s.RuleID ?? "").Replace("\"", "\"\"");
                sb.AppendLine($"\"{rule}\",{s.Count}");
            }
            File.WriteAllText(sv.FileName, sb.ToString(), Encoding.UTF8);
            MessageBox.Show("Сводка сохранена.", "GitLeaks", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ===== Сохранение/загрузка состояния =====
        private string AppDataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GitleaksRunner");
        private string SettingsPath => Path.Combine(AppDataDir, "settings.json");

        private void LoadStateSafe()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                    var state = JsonSerializer.Deserialize<AppState>(json);
                    if (state != null) _state = state;
                }
            }
            catch { /* игнорируем, оставляем дефолты */ }

            txtSource.Text = _state.SourcePath ?? "";
            txtConfig.Text = _state.ConfigPath ?? "";
            txtOutputDir.Text = _state.OutputDir ?? "";
            txtCustomArgs.Text = _state.CustomArgs ?? "";
            cmbReportFormat.SelectedItem = string.IsNullOrWhiteSpace(_state.ReportFormat) ? "json" : _state.ReportFormat;

            chkNoGit.Checked = _state.NoGit;
            chkVerbose.Checked = _state.Verbose;
            chkExitCodeZero.Checked = _state.ExitCodeZero;
            chkNoBanner.Checked = _state.NoBanner;
            chkFollowSymlinks.Checked = _state.FollowSymlinks;
            chkRedact.Checked = _state.Redact;

            chkScanArchives.Checked = _state.ScanArchives;
            if (_state.ArchiveDepth >= 1) numArchiveDepth.Value = Math.Min(Math.Max(_state.ArchiveDepth, 1), 10);
            if (_state.DecodeDepth >= 0) numDecodeDepth.Value = Math.Min(Math.Max(_state.DecodeDepth, 0), 10);

            if (_state.SourceIsFolder) rbSourceFolder.Checked = true; else rbSourceFile.Checked = true;

            if (_state.WindowWidth > 0 && _state.WindowHeight > 0)
            {
                Width = _state.WindowWidth;
                Height = _state.WindowHeight;
            }
        }

        private void SaveStateSafe()
        {
            try
            {
                Directory.CreateDirectory(AppDataDir);
                _state.SourcePath = txtSource.Text.Trim();
                _state.ConfigPath = txtConfig.Text.Trim();
                _state.OutputDir = txtOutputDir.Text.Trim();
                _state.CustomArgs = txtCustomArgs.Text.Trim();
                _state.ReportFormat = cmbReportFormat.SelectedItem?.ToString() ?? "json";

                _state.NoGit = chkNoGit.Checked;
                _state.Verbose = chkVerbose.Checked;
                _state.ExitCodeZero = chkExitCodeZero.Checked;
                _state.NoBanner = chkNoBanner.Checked;
                _state.FollowSymlinks = chkFollowSymlinks.Checked;
                _state.Redact = chkRedact.Checked;

                _state.ScanArchives = chkScanArchives.Checked;
                _state.ArchiveDepth = (int)numArchiveDepth.Value;
                _state.DecodeDepth = (int)numDecodeDepth.Value;

                _state.SourceIsFolder = rbSourceFolder.Checked;

                _state.WindowWidth = Width;
                _state.WindowHeight = Height;

                var json = JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json, Encoding.UTF8);
            }
            catch
            {
                // не мешаем закрытию
            }
        }

        private class AppState
        {
            public string? SourcePath { get; set; }
            public string? ConfigPath { get; set; }
            public string? OutputDir { get; set; }
            public string? ReportFormat { get; set; } = "json";
            public string? CustomArgs { get; set; }
            public bool NoGit { get; set; } = true;
            public bool Verbose { get; set; } = true;
            public bool ExitCodeZero { get; set; } = true;
            public bool NoBanner { get; set; }
            public bool FollowSymlinks { get; set; }
            public bool Redact { get; set; }
            public bool ScanArchives { get; set; } = true;
            public int ArchiveDepth { get; set; } = 2;
            public int DecodeDepth { get; set; } = 0;
            public bool SourceIsFolder { get; set; } // false => File/Archive
            public int WindowWidth { get; set; }
            public int WindowHeight { get; set; }
        }
    }
}
