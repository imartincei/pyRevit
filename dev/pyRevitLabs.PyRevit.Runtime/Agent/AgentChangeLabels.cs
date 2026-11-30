using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

using pyRevitLabs.Json.Linq;

namespace PyRevitLabs.PyRevit.Runtime.Agent {
    /// <summary>
    /// What one changed element is, as the user sees it: the group it is counted under and the
    /// name it is listed by. Built from the model by <c>AgentElementLabels</c>.
    /// </summary>
    internal sealed class AgentChangeLabel {
        public AgentChangeLabel(long id, string group, string name, string ownerView, bool isInternal) {
            Id = id;
            Group = group;
            Name = name;
            OwnerView = ownerView;
            IsInternal = isInternal;
        }

        public long Id { get; }

        /// <summary>
        /// The category name, <c>View Templates</c> for a view template, or the API class name
        /// for an element without a category.
        /// </summary>
        public string Group { get; }

        public string Name { get; }

        /// <summary>The name of the view a view-specific element (a dimension, a tag) belongs to.</summary>
        public string OwnerView { get; }

        /// <summary>
        /// True for bookkeeping Revit creates or updates on its own around a real change, such as
        /// a floor's sketch or a new view's sun path. Counted, never listed by name.
        /// </summary>
        public bool IsInternal { get; }

        public JObject ToJson() {
            var json = new JObject {
                ["id"] = Id,
                ["group"] = Group,
                ["name"] = Name,
            };
            if (OwnerView != null)
                json["owner_view"] = OwnerView;
            if (IsInternal)
                json["internal"] = true;
            return json;
        }
    }

    /// <summary>
    /// Builds the change section of the approval prompt: added, modified and deleted elements,
    /// each counted by group with a few names.
    /// </summary>
    /// <remarks>
    /// Internal elements are only counted, so the elements the script meant to change stay
    /// visible: a new floor adds a sketch, a sketch plane and its sketch lines, a new view adds
    /// a sun path and a work plane grid. Deleted elements can be named only from a dry run of the
    /// same script; without one the prompt says they are not identified instead of hiding them.
    /// </remarks>
    internal static class AgentApprovalSummary {
        internal const int MaxGroups = 8;
        internal const int MaxNames = 3;

        /// <param name="deletedLabels">Labels for every deleted element, or null when they
        /// could not be identified.</param>
        public static string Describe(
            IReadOnlyCollection<AgentChangeLabel> added,
            IReadOnlyCollection<AgentChangeLabel> modified,
            int deletedCount,
            IReadOnlyCollection<AgentChangeLabel> deletedLabels) {
            var text = new StringBuilder();
            AppendSection(text, "ADDED", added);
            AppendSection(text, "MODIFIED", modified);
            if (deletedCount > 0) {
                if (deletedLabels == null)
                    text.AppendLine("DELETED: " + deletedCount
                        + " - not identified, because the agent did not dry-run this script first.");
                else
                    AppendSection(text, "DELETED", deletedLabels);
            }
            return text.Length == 0 ? "No changes." : text.ToString().TrimEnd();
        }

        private static void AppendSection(StringBuilder text, string heading, IReadOnlyCollection<AgentChangeLabel> labels) {
            if (labels.Count == 0)
                return;
            var shown = labels.Where(label => !label.IsInternal).ToList();
            var internalCount = labels.Count - shown.Count;

            text.Append(heading + ": " + shown.Count);
            if (internalCount > 0)
                text.Append("   (+" + internalCount + " Revit internal" + (internalCount == 1 ? ")" : "s)"));
            text.AppendLine();

            var groups = shown
                .GroupBy(label => label.Group)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var group in groups.Take(MaxGroups))
                text.AppendLine("  " + group.Key + ": " + group.Count() + Names(group));
            if (groups.Count > MaxGroups) {
                var rest = groups.Skip(MaxGroups).ToList();
                text.AppendLine("  +" + rest.Count + " more categories (" + rest.Sum(group => group.Count()) + " elements)");
            }
        }

        private static string Names(IEnumerable<AgentChangeLabel> group) {
            var names = group
                .Select(label => label.OwnerView == null ? label.Name : label.Name + " in " + label.OwnerView)
                .Where(name => !string.IsNullOrEmpty(name))
                .Distinct()
                .ToList();
            if (names.Count == 0)
                return "";
            var listed = string.Join(", ", names.Take(MaxNames));
            return " - " + (names.Count > MaxNames ? listed + ", +" + (names.Count - MaxNames) + " more" : listed);
        }
    }

    /// <summary>
    /// Remembers the deleted elements of the last dry run, so the approval prompt of the
    /// matching modify run can name them.
    /// </summary>
    /// <remarks>
    /// A modify run's prompt is built while its deletions are in effect, so the deleted
    /// elements can't be read. A dry run rolls back first, which brings them back to be read.
    /// Invariant: labels are reused only for a modify run on the same document, with the same
    /// script and inputs, that deletes exactly the same element ids; anything else gets none.
    /// The labels always come from the host reading the model, never from the agent.
    /// Holds one entry, replaced by every dry run. Used on Revit's main thread only.
    /// </remarks>
    internal sealed class AgentDeletedLabelCache {
        private string key;
        private Dictionary<long, AgentChangeLabel> labels;

        public static string KeyOf(string document, string script, string inputsJson) {
            using (var sha = SHA256.Create()) {
                var bytes = Encoding.UTF8.GetBytes(document + "\0" + script + "\0" + (inputsJson ?? ""));
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
            }
        }

        public void Remember(string runKey, IEnumerable<AgentChangeLabel> deleted) {
            key = runKey;
            labels = deleted.GroupBy(label => label.Id).ToDictionary(group => group.Key, group => group.First());
        }

        public void Forget() {
            key = null;
            labels = null;
        }

        /// <returns>The remembered labels, or null when the last dry run was a different run or
        /// deleted a different set of elements.</returns>
        public IReadOnlyCollection<AgentChangeLabel> Match(string runKey, ICollection<long> deletedIds) {
            if (labels == null || runKey != key || deletedIds.Count != labels.Count)
                return null;
            var matched = new List<AgentChangeLabel>(deletedIds.Count);
            foreach (var id in deletedIds) {
                if (!labels.TryGetValue(id, out var label))
                    return null;
                matched.Add(label);
            }
            return matched;
        }
    }
}
