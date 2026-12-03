
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LiveChartsCore.Drawing;
using LiveChartsCore.SkiaSharpView.Avalonia;
using ParserSites.Classes;
using ParserSites.Model;
using ParserSites.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using ClosedXML.Excel;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace ParserSites.Views;

public partial class MainView : UserControl
{
    private string Site { get; set; } = "";

    private List<Tag<object>> lstParserLine { get; set; } = new List<Tag<object>>();
    private MainViewModel _dataContext { get; set; }


    public MainView()
    {
        InitializeComponent();
    }

    private void Button_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        string text = this.FindControl<TextBox>("SiteAddress").Text;

        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        this.FindControl<NativeWebView>("ParsersSites").Source = new Uri(text);

        this.Opacity = .25;
        this.IsEnabled = false;
    }

    private void SiteAddress_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter)
        {
            Button_Click(sender, e);
        }
    }

    private async void ParsersSites_NavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            string? html = await ((NativeWebView)sender).InvokeScript("document.documentElement.outerHTML");

            //Думаю если я сделаю 2 парсинга подряд, то получу что первый останется поверх первого
            _dataContext = this.DataContext as MainViewModel;

            if (html != null)
            {
                Site = html;

                _dataContext.GetSite = await Task.Run(() => AnalysisText(Site)); //Получаем данные

                _dataContext.CharData = _dataContext.GetSite
                    .GroupBy(x => x.Name)
                    .Select(g => (object)new KeyValuePair<string, double[]>(
                        g.Key,
                        new double[] { g.Count() }))
                    .ToList();

                _dataContext.AnalysisCharData = _dataContext.GetSite
                    .GroupBy(x => x.Name).ToDictionary(s => s.Key, s => s.Key.Count());

                _dataContext.AnalysisCharData.OrderBy(s => s.Value);

            }
        }

        this.Opacity = 1;
        this.IsEnabled = true;
    }

    private List<Tag<object>> AnalysisText(string text)
    {
        lstParserLine.Clear();
        int positionTag = 0;
        text = JsonSerializer.Deserialize<string>(text);
        text = WebUtility.HtmlDecode(text);

        int endHtml = text.LastIndexOf("</html", StringComparison.Ordinal);

        while (positionTag != endHtml)
        {
            var openTag = text.IndexOf('<', positionTag);
            if (openTag == -1) break;

            var space = text.IndexOf(' ', openTag);

            if (space == -1) space = text.Length;

            positionTag = openTag;

            if (space - openTag == 1) //Ловить условия логических операций
            {
                positionTag = space + 1;
                continue;
            }

            string nameTag = text[(positionTag + 1)..space].Trim();

            var closeTag = nameTag != "!--"
                ? text.IndexOf('>', positionTag)
                : text.IndexOf("-->", positionTag, StringComparison.Ordinal);
            if (closeTag == -1) break; //тег не закрыт до конца документа

            if (space > closeTag)
            {
                space = closeTag;
                nameTag = text[(positionTag + 1)..space].Trim();
                closeTag = nameTag != "!--"
                    ? text.IndexOf('>', positionTag)
                    : text.IndexOf("-->", positionTag, StringComparison.Ordinal);
            }

            if (nameTag.Contains('/'))
            {
                positionTag = closeTag + 1;
                continue;
            }

            if (space == closeTag)
            {
                positionTag = closeTag + 1;
                continue;
            }

            lstParserLine.Add(new()
            {
                Name = nameTag,
            });

            // Позиция начала тега в тексте — для дерева вложенности и UI
            int newIndex = lstParserLine.Count - 1;
            lstParserLine[newIndex].Position = positionTag;

            int lastIndex = lstParserLine.Count - 1;

            //Проверяем комментарии
            if (nameTag != "!--")
            {
                var lstAtr = text[(positionTag + nameTag.Length + 2)..closeTag].Split(' ');

                //Жёсткий костыль но хочу проверить
                try
                {
                    for (var i = 0; i < lstAtr.Length; i++)
                    {
                        string word = lstAtr[i];

                        while (word.Contains('='))
                        {
                            var parts = word.Split('=');
                            if (parts.Length != 2) break;

                            word = string.Join("=", parts.Where(s => s.Length > 0));
                            if (word.Split('=')[1].Count(c => c == '\"') % 2 != 0)
                            {
                                i++;
                                word += " " + lstAtr[i];
                            }
                            else
                            {
                                break;
                            }
                        }

                        var lst = word.TrimEnd('/').Split('=');

                        lstParserLine[lastIndex].Atribute.Add
                        (
                            new Atribute()
                            {
                                Name = lst[0],
                                Value = lst[1]
                            }
                        );
                    }
                }
                catch
                {
                    if (IsSelfClosing(text, closeTag))
                    {
                        lstParserLine[newIndex].IsSelfClosing = true;
                        lstParserLine[newIndex].EndPosition = closeTag + 1;
                        positionTag = closeTag + 1;
                        continue;
                    }

                    lstParserLine.RemoveAt(lstParserLine.Count - 1);
                    positionTag = closeTag + 1;
                    continue;
                }

                if (IsSelfClosing(text, closeTag))
                {
                    lstParserLine[newIndex].IsSelfClosing = true;
                    lstParserLine[newIndex].EndPosition = closeTag + 1;
                    positionTag = closeTag + 1;
                    continue;
                }

                var closeNode = FindCloseTag(text, nameTag, positionTag);

                // конец элемента: либо после "</имя>", либо (если закрылся сам в себя) после '>'
                lstParserLine[newIndex].EndPosition = closeNode != -1
                    ? closeNode + nameTag.Length + 3
                    : closeTag + 1;

                if (closeNode != -1)
                {
                    string elm = text[(closeTag + 1)..closeNode];

                    lstParserLine[lastIndex].Value = elm;
                }

                positionTag = closeTag + 1;
            }
            else
            {
                string elm = text[positionTag..(closeTag + 3)];

                lstParserLine[lastIndex].Value = elm;
                lstParserLine[lastIndex].EndPosition = closeTag + 3; // "-->"

                positionTag = closeTag + 1;
            }
        }

        FillDepthByPositions(lstParserLine);
        return lstParserLine;
    }

    private void FillDepthByPositions(List<Tag<object>> tags)
    {
        var stack = new Stack<int>();

        for (int i = 0; i < tags.Count; i++)
        {
            while (stack.Count > 0 && tags[stack.Peek()].EndPosition < tags[i].Position)
                stack.Pop();

            tags[i].Depth = stack.Count;

            if (!tags[i].IsSelfClosing)   // ← самозакрывающиеся не оборачивают ничего
                stack.Push(i);
        }
    }

    private int FindCloseTag(string text, string nameTag, int positionOpenTag)
    {
        string closePrefix = "</" + nameTag;

        int depth = 1;                 // открывающий тег уже «открыт» — это мы его вызвали
        int pos = positionOpenTag + 1; // начинаем поиск ПОСЛЕ него

        while (true)
        {
            int lt = text.IndexOf('<', pos);
            if (lt == -1) return -1;

            var rest = text.AsSpan(lt);

            if (rest.StartsWith(closePrefix) && IsNameBoundary(text, lt + closePrefix.Length))
            {
                depth--;
                if (depth == 0) return lt;
                pos = lt + 2;
            }
            else if (rest[0] == '<' && !rest.StartsWith("</") &&
                     rest.Length > 1 + nameTag.Length &&
                     rest.Slice(1).StartsWith(nameTag) &&
                     IsNameBoundary(text, lt + 1 + nameTag.Length))
            {
                depth++;
                pos = lt + 1;
            }
            else
            {
                pos = lt + 1; // любой другой тег или '<' в тексте
            }
        }
    }

    private static bool IsSelfClosing(string text, int closeTag)
    {
        return closeTag > 0 && text[closeTag - 1] == '/';
    }

    private static bool IsNameBoundary(string text, int index)
    {
        if (index >= text.Length) return true;
        char c = text[index];
        return c == '>' || c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '/';
    }

    private void ListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _dataContext.SelectedTag = ((ListBox)sender).SelectedItem as Tag<object>;
    }

    private void PieChart_PointerPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (sender is not PieChart pieChart)
            return;

        var position = e.GetCurrentPoint(pieChart).Position;

        var points = pieChart.GetPointsAt(
            new LvcPointD((float)position.X, (float)position.Y));

        var clickedSector = points.FirstOrDefault();

        if (clickedSector is null)
            return;

        string sectorName = clickedSector.Context.Series.Name ?? string.Empty;

        if (string.IsNullOrEmpty(sectorName))
        {
            return;
        }

        _dataContext.SelectedCharData = _dataContext.GetSite
            .Where(x => x.Name == sectorName).ToList();
    }
    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;

        var topLevel = TopLevel.GetTopLevel(this);
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт",
            SuggestedFileName = "site",
            FileTypeChoices =
            [
                new FilePickerFileType("Excel (.xlsx)") { Patterns = ["*.xlsx"] },
                new FilePickerFileType("CSV (.csv)")    { Patterns = ["*.csv"]  }
            ]
        });
        if (file is null) return;


        var ext = System.IO.Path.GetExtension(file.Path.LocalPath);
        if (ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            await ExportXlsx(file, vm);
        else
            await ExportCsv(file, vm);
    }
    private const int MaxCellLength = 32767; 

    //Проверка что упираемся в лимит ячейки
    private static string Cell(object? value)
    {
        var s = value?.ToString() ?? "";
        return s.Length <= MaxCellLength ? s : s[..MaxCellLength];
    }

    private static async Task ExportXlsx(IStorageFile file, MainViewModel vm)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.AddWorksheet("Site");

        ws.Cell(1, 1).Value = "Name";
        ws.Cell(1, 2).Value = "Attributes";
        ws.Cell(1, 3).Value = "Value";

        var header = ws.Range(1, 1, 1, 3);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#D9D9D9");
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var row = 2;
        foreach (var node in vm.GetSite)
        {
            ws.Cell(row, 1).Value = Cell(node.Name);

            var attrCell = ws.Cell(row, 2);
            attrCell.Value = Cell(string.Join(Environment.NewLine,
                node.Atribute.Select(a => $"{a.Name}={a.Value}")));
            attrCell.Style.Alignment.WrapText = true;

            ws.Cell(row, 3).Value = Cell(node.Value);
            row++;
        }

        ws.Column(1).AdjustToContents();
        ws.Column(2).Width = 45;          

        ws.Column(3).AdjustToContents();
        ws.SheetView.FreezeRows(1);

        await using var stream = await file.OpenWriteAsync();
        workbook.SaveAs(stream);
    }

    private static async Task ExportCsv(IStorageFile file, MainViewModel vm)
    {
        static string Q(string? s) => $"\"{(s ?? "").Replace("\"", "\"\"")}\"";

        var sb = new StringBuilder();
        sb.AppendLine("Name;Attributes;Value");
        foreach (var node in vm.GetSite)
        {
            var attrs = Cell(string.Join('\n',
                node.Atribute.Select(a => $"{a.Name}={a.Value}")));
            sb.AppendLine($"{Q(Cell(node.Name))};{Q(attrs)};{Q(Cell(node.Value))}");
        }

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        await writer.WriteAsync(sb.ToString());
    }
}