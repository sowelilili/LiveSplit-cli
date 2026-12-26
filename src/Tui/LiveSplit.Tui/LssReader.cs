using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.Model.RunFactories;
using LiveSplit.UI;
using System;
using System.IO;
using System.Linq;
using System.Xml;

namespace LiveSplit.Tui;

/// <summary>
/// Opens splits. The backend leaves parsing to the native livesplit-core, which understands the formats of all kinds of
/// timers. If that hasn't been built, LiveSplit's own files can still be read.
/// </summary>
public static class SplitsReader
{
    public static IRun Read(Stream stream, string filePath, IComparisonGeneratorsFactory generators)
        => LiveSplitCoreFactory.IsAvailable
            ? new StandardFormatsRunFactory(stream, filePath).Create(generators)
            : ReadLss(stream, filePath, generators);

    public static IRun ReadLss(Stream stream, string filePath, IComparisonGeneratorsFactory generators)
    {
        var document = new XmlDocument { XmlResolver = null };
        document.Load(stream);
        XmlElement root = document["Run"] ?? throw new InvalidDataException("This is not a LiveSplit file. Other formats need livesplit-core, see build-native.sh.");
        if (SettingsHelper.ParseAttributeVersion(root) < new Version(1, 6))
        {
            throw new InvalidDataException("Files of LiveSplit before version 1.6 need livesplit-core, see build-native.sh.");
        }

        string Text(XmlElement parent, string name) => parent?[name]?.InnerText ?? "";
        var run = new Run(generators)
        {
            GameIcon = SettingsHelper.GetImageFromElement(root["GameIcon"]),
            GameName = Text(root, "GameName"),
            CategoryName = Text(root, "CategoryName"),
            Offset = SettingsHelper.ParseTimeSpan(root["Offset"]),
            AttemptCount = SettingsHelper.ParseInt(root["AttemptCount"]),
            LayoutPath = Text(root, "LayoutPath") is { Length: > 0 } layout ? layout : null
        };

        if (root["Metadata"] is { } metadata)
        {
            run.Metadata.RunID = metadata["Run"]?.GetAttribute("id");
            run.Metadata.PlatformName = Text(metadata, "Platform");
            run.Metadata.UsesEmulator = metadata["Platform"]?.GetAttribute("usesEmulator") == "True";
            run.Metadata.RegionName = Text(metadata, "Region");
            foreach (XmlElement variable in metadata["Variables"]?.ChildNodes.OfType<XmlElement>() ?? [])
            {
                run.Metadata.VariableValueNames[variable.GetAttribute("name")] = variable.InnerText;
            }

            foreach (XmlElement variable in metadata["CustomVariables"]?.ChildNodes.OfType<XmlElement>() ?? [])
            {
                run.Metadata.GetOrAddCustomVariable(variable.GetAttribute("name")).AsPermanent().Value = variable.InnerText;
            }
        }

        foreach (XmlElement attempt in root["AttemptHistory"]?.ChildNodes.OfType<XmlElement>() ?? [])
        {
            run.AttemptHistory.Add(Attempt.ParseXml(attempt));
        }

        foreach (XmlElement node in root["Segments"].ChildNodes.OfType<XmlElement>())
        {
            var segment = new Segment(Text(node, "Name"))
            {
                Icon = SettingsHelper.GetImageFromElement(node["Icon"]),
                BestSegmentTime = node["BestSegmentTime"] is { } best ? Time.FromXml(best) : default
            };
            foreach (XmlElement time in node["SplitTimes"]?.ChildNodes.OfType<XmlElement>() ?? [])
            {
                string name = time.GetAttribute("name");
                if (!run.CustomComparisons.Contains(name))
                {
                    run.CustomComparisons.Add(name);
                }

                segment.Comparisons[name] = Time.FromXml(time);
            }

            foreach (XmlElement time in node["SegmentHistory"]?.ChildNodes.OfType<XmlElement>() ?? [])
            {
                segment.SegmentHistory[int.Parse(time.GetAttribute("id"))] = Time.FromXml(time);
            }

            run.Add(segment);
        }

        if (run.Count == 0)
        {
            throw new InvalidDataException("There are no segments in this file.");
        }

        run.AutoSplitterSettings = document.CreateElement("AutoSplitterSettings");
        run.AutoSplitterSettings.InnerXml = root["AutoSplitterSettings"]?.InnerXml ?? "";
        run.AutoSplitterSettings.SetAttribute("gameName", run.GameName);
        run.FilePath = string.IsNullOrEmpty(filePath) ? null : filePath;
        return run;
    }
}
