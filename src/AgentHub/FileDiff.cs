using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using DiffPlex;
using DiffPlex.Chunkers;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace AgentHub
{
    internal partial class Desk
    {
        struct FileLine
        {
            public int Old,New,Kind;
            public FileLine(int oldNumber,int newNumber,int kind)
            {
                Old=oldNumber;New=newNumber;Kind=kind;
            }
        }
        sealed class FileLineCounts
        {
            public int Added,Removed;
        }
        sealed class DiffMap
        {
            public string Combined;
            public readonly List<FileLine> Lines=new List<FileLine>();
            public readonly List<int> Anchors=new List<int>();
            public int Added,Removed;
            public readonly Dictionary<int,int> Markers=new Dictionary<int,int>();
            static DiffPlex.Model.DiffResult Difference(string before,string after)
            {
                return new Differ().CreateDiffs(before,after,false,false,LineEndingsPreservingChunker.Instance);
            }
            internal static FileLineCounts CountChanges(EditRevision revision)
            {
                if (revision==null || !revision.Before.CanRestore || !revision.After.CanRestore) return null;
                var counts=new FileLineCounts();
                if (!revision.Before.Exists || !revision.After.Exists) {
                    if (revision.After.Exists) counts.Added=CountLines(revision.After.Text);
                    else counts.Removed=CountLines(revision.Before.Text);
                    return counts;
                }
                foreach (var block in Difference(revision.Before.Text,revision.After.Text).DiffBlocks) {
                    counts.Added+=block.InsertCountB;
                    counts.Removed+=block.DeleteCountA;
                }
                return counts;
            }
            static int CountLines(string text)
            {
                int total=0;
                for (int index=0;index<text.Length;index++) {
                    if (text[index]=='\n') total++;
                    else if (text[index]=='\r' && (index+1==text.Length || text[index+1]!='\n')) total++;
                }
                if (text.Length>0 && text[text.Length-1]!='\r' && text[text.Length-1]!='\n') total++;
                return total;
            }
            internal static DiffMap Compare(string before,string after)
            {
                var map=new DiffMap();
                var result=Difference(before,after);
                var oldLines=result.PiecesOld;
                var newLines=result.PiecesNew;
                var display=new StringBuilder(Math.Max(before.Length,after.Length));
                Action<string,int,int,int> append=delegate(string text,int oldNumber,int newNumber,int kind) {
                    if (map.Lines.Count>0) display.Append('\n');
                    display.Append(text.TrimEnd('\r','\n'));
                    map.Lines.Add(new FileLine(oldNumber,newNumber,kind));
                };
                int oldIndex=0,newIndex=0;
                foreach (var block in result.DiffBlocks) {
                    while (oldIndex<block.DeleteStartA) {
                        append(oldLines[oldIndex],oldIndex+1,newIndex+1,0);
                        oldIndex++;newIndex++;
                    }
                    map.Anchors.Add(map.Lines.Count+1);
                    if (block.DeleteCountA>0) map.Markers[Math.Min(newIndex+1,Math.Max(1,newLines.Count))]=-1;
                    for (int count=0;count<block.DeleteCountA;count++,oldIndex++)
                        append(oldLines[oldIndex],oldIndex+1,0,-1);
                    for (int count=0;count<block.InsertCountB;count++,newIndex++) {
                        map.Markers[newIndex+1]=1;
                        append(newLines[newIndex],0,newIndex+1,1);
                    }
                    map.Added+=block.InsertCountB;map.Removed+=block.DeleteCountA;
                }
                while (newIndex<newLines.Count) {
                    append(newLines[newIndex],oldIndex+1,newIndex+1,0);
                    oldIndex++;newIndex++;
                }
                map.Combined=display.ToString();
                return map;
            }
        }

        sealed class ChangeNumbers:FrameworkElement,IBackgroundRenderer
        {
            readonly TextView view;
            readonly Typeface font=new Typeface(new FontFamily("Cascadia Mono, Consolas"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
            readonly bool paired;
            readonly int digits;
            DiffMap map;
            public KnownLayer Layer { get { return KnownLayer.Background; } }
            public ChangeNumbers(TextView target,bool review,int count)
            {
                view=target;paired=review;
                digits=Math.Max(2,count.ToString(CultureInfo.InvariantCulture).Length);
                Width=paired?digits*15+40:digits*7.5+27;
                ClipToBounds=true;
                view.VisualLinesChanged+=delegate { InvalidateVisual(); };
                view.ScrollOffsetChanged+=delegate { InvalidateVisual(); };
            }
            public void Update(DiffMap value)
            {
                map=value;InvalidateVisual();view.InvalidateLayer(KnownLayer.Background);
            }
            FileLine Entry(int number)
            {
                if (map!=null && paired && number>0 && number<=map.Lines.Count) return map.Lines[number-1];
                int sign=0;
                if (!paired && map!=null) map.Markers.TryGetValue(number,out sign);
                return new FileLine(0,number,sign);
            }
            public void Draw(TextView textView,DrawingContext drawing)
            {
                if (map==null || !textView.VisualLinesValid) return;
                foreach (var line in textView.VisualLines) {
                    var entry=Entry(line.FirstDocumentLine.LineNumber);
                    if (entry.Kind==0 || (!paired && entry.Kind<0)) continue;
                    drawing.DrawRectangle(Paint(entry.Kind>0?AddFill:RemoveFill),null,
                        new Rect(0,line.VisualTop-textView.ScrollOffset.Y,textView.ActualWidth,line.Height));
                }
            }
            void Number(DrawingContext drawing,string text,string ink,double right,double top,double height)
            {
                var glyph=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,font,12.5,Paint(ink),
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                drawing.DrawText(glyph,new Point(right-glyph.Width,top+(height-glyph.Height)*.5));
            }
            protected override void OnRender(DrawingContext drawing)
            {
                if (!view.VisualLinesValid) return;
                foreach (var line in view.VisualLines) {
                    var entry=Entry(line.FirstDocumentLine.LineNumber);
                    double top=line.VisualTop-view.ScrollOffset.Y;
                    string ink=entry.Kind==0?Muted:entry.Kind>0?AddInk:RemoveInk;
                    if (entry.Kind!=0) {
                        if (paired) drawing.DrawRectangle(Paint(entry.Kind>0?AddFill:RemoveFill),null,new Rect(0,top,Width,line.Height));
                        drawing.DrawRectangle(Paint(ink),null,new Rect(0,top,3,line.Height));
                        if (paired) Number(drawing,entry.Kind>0?"+":"−",ink,Width-7,top,line.Height);
                    }
                    if (paired && entry.Old>0) Number(drawing,entry.Old.ToString(),ink,Width-digits*7.5-32,top,line.Height);
                    if (entry.New>0) Number(drawing,entry.New.ToString(),ink,Width-(paired?20:12),top,line.Height);
                }
            }
        }

        sealed class CodeColors:DocumentColorizingTransformer
        {
            readonly bool hashComments;
            static readonly Regex tokens=new Regex(
                @"(?<comment>//.*$|/\*.*?\*/|<!--.*?-->)|(?<hash>#.*$)|(?<str>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')|(?<num>\b(?:0[xX][0-9a-fA-F]+|\d+(?:\.\d+)?)\b)|(?<word>[\p{L}_$][\p{L}\d_$]*)",
                RegexOptions.Compiled|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(30));
            static readonly HashSet<string> keywords=new HashSet<string>(
                ("import from as using new public private protected internal namespace class struct enum interface static readonly const abstract virtual override " +
                 "void int float double string bool long var let function export default return if elif else for foreach while do break continue switch case " +
                 "def in with async await yield try catch except finally throw raise pass lambda this self is not and or of null true false None True False " +
                 "package func type go defer map range end extends implements include require final sealed partial get set out ref params").Split(' '));
            public CodeColors(string extension)
            {
                hashComments=new [] { ".py",".pyw",".rb",".ps1",".sh",".yaml",".yml",".toml",".r",".ini" }.Contains(extension);
            }
            protected override void ColorizeLine(DocumentLine line)
            {
                if (line.Length==0 || line.Length>10000) return;
                string source=CurrentContext.Document.GetText(line);
                try {
                    foreach (Match match in tokens.Matches(source)) {
                        string color;
                        if (match.Groups["comment"].Success || match.Groups["hash"].Success && hashComments) color=darkTheme?"#89979F":"#687870";
                        else if (match.Groups["str"].Success) color=darkTheme?"#ACD991":"#167546";
                        else if (match.Groups["num"].Success) color=darkTheme?"#82D3FF":"#006998";
                        else if (keywords.Contains(match.Value)) color=darkTheme?"#FF968A":"#B33447";
                        else if (match.Index+match.Length<source.Length && source[match.Index+match.Length]=='(') color=darkTheme?"#CEACFF":"#7846A1";
                        else if (Char.IsUpper(match.Value[0])) color=darkTheme?"#EBBE8B":"#955B03";
                        else continue;
                        int start=line.Offset+match.Index;
                        ChangeLinePart(start,start+match.Length,element=>element.TextRunProperties.SetForegroundBrush(Paint(color)));
                    }
                } catch (RegexMatchTimeoutException) {}
            }
        }
    }
}
