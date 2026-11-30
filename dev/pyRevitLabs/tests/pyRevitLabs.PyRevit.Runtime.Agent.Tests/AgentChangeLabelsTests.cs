using System.Collections.Generic;
using System.Linq;

namespace PyRevitLabs.PyRevit.Runtime.Agent.Tests {
    [Trait("Environment", "HostFree")]
    [Trait("Level", "Unit")]
    public sealed class AgentApprovalSummaryTests {
        private static AgentChangeLabel Label(long id, string group, string name = null, string ownerView = null, bool isInternal = false) {
            return new AgentChangeLabel(id, group, name, ownerView, isInternal);
        }

        private static readonly AgentChangeLabel[] None = new AgentChangeLabel[0];

        [Fact]
        public void AddedElementsAreGroupedAndNamedWhileRevitInternalsAreOnlyCounted() {
            var added = new List<AgentChangeLabel> {
                Label(1, "Levels", "AGENT LEVEL"),
                Label(2, "Floors", "Generic 12\""),
            };
            added.AddRange(Enumerable.Range(3, 7).Select(id => Label(id, "<Sketch>", "Model Lines", isInternal: true)));

            var text = AgentApprovalSummary.Describe(added, None, 0, None);

            Assert.Equal(
                "ADDED: 2   (+7 Revit internals)\n"
                + "  Floors: 1 - Generic 12\"\n"
                + "  Levels: 1 - AGENT LEVEL",
                text.Replace("\r\n", "\n"));
        }

        [Fact]
        public void ModifiedViewTemplatesGetTheirOwnGroup() {
            var modified = new[] {
                Label(1, "View Templates", "CEI-Drafting View"),
                Label(2, "Element", isInternal: true),
            };

            var text = AgentApprovalSummary.Describe(None, modified, 0, None);

            Assert.StartsWith("MODIFIED: 1   (+1 Revit internal)", text);
            Assert.Contains("View Templates: 1 - CEI-Drafting View", text);
        }

        [Fact]
        public void DeletedElementsAreNamedWithTheirViewWhenADryRunIdentifiedThem() {
            var deleted = new[] {
                Label(1, "Floors", "Generic 12\""),
                Label(2, "Dimensions", "Linear", "Level 1"),
                Label(3, "Dimensions", "Linear", "Level 1"),
                Label(4, "Sketch", isInternal: true),
            };

            var text = AgentApprovalSummary.Describe(None, None, deleted.Length, deleted);

            Assert.StartsWith("DELETED: 3   (+1 Revit internal)", text);
            Assert.Contains("Dimensions: 2 - Linear in Level 1", text);
            Assert.Contains("Floors: 1 - Generic 12\"", text);
        }

        [Fact]
        public void UnidentifiedDeletionsAreCountedAndSaySo() {
            var text = AgentApprovalSummary.Describe(None, None, 10, null);

            Assert.Equal("DELETED: 10 - not identified, because the agent did not dry-run this script first.", text);
        }

        [Fact]
        public void NamesAndGroupsAreCapped() {
            var added = Enumerable.Range(1, 5).Select(id => Label(id, "Walls", "Wall " + id))
                .Concat(Enumerable.Range(1, AgentApprovalSummary.MaxGroups + 2).Select(id => Label(100 + id, "Group " + id, "x")))
                .ToList();

            var text = AgentApprovalSummary.Describe(added, None, 0, None);

            Assert.Contains("Walls: 5 - Wall 1, Wall 2, Wall 3, +2 more", text);
            Assert.Contains("+3 more categories (3 elements)", text);
        }

        [Fact]
        public void AnEmptyChangeSetSaysSo() {
            Assert.Equal("No changes.", AgentApprovalSummary.Describe(None, None, 0, None));
        }
    }

    [Trait("Environment", "HostFree")]
    [Trait("Level", "Unit")]
    public sealed class AgentDeletedLabelCacheTests {
        private static readonly string Key = AgentDeletedLabelCache.KeyOf("Model.rvt", "doc.Delete(x)", "{}");

        private static AgentDeletedLabelCache CacheWith(params long[] ids) {
            var cache = new AgentDeletedLabelCache();
            cache.Remember(Key, ids.Select(id => new AgentChangeLabel(id, "Dimensions", "Linear", null, false)));
            return cache;
        }

        [Fact]
        public void TheSameRunDeletingTheSameElementsGetsTheLabels() {
            var labels = CacheWith(4, 5).Match(Key, new long[] { 5, 4 });

            Assert.Equal(new long[] { 5, 4 }, labels.Select(label => label.Id));
        }

        [Fact]
        public void ADifferentScriptDocumentOrInputsGetsNoLabels() {
            var cache = CacheWith(4, 5);

            Assert.Null(cache.Match(AgentDeletedLabelCache.KeyOf("Model.rvt", "doc.Delete(y)", "{}"), new long[] { 4, 5 }));
            Assert.Null(cache.Match(AgentDeletedLabelCache.KeyOf("Other.rvt", "doc.Delete(x)", "{}"), new long[] { 4, 5 }));
            Assert.Null(cache.Match(AgentDeletedLabelCache.KeyOf("Model.rvt", "doc.Delete(x)", "{\"a\":1}"), new long[] { 4, 5 }));
        }

        [Fact]
        public void DeletingMoreFewerOrOtherElementsGetsNoLabels() {
            var cache = CacheWith(4, 5);

            Assert.Null(cache.Match(Key, new long[] { 4, 5, 6 }));
            Assert.Null(cache.Match(Key, new long[] { 4 }));
            Assert.Null(cache.Match(Key, new long[] { 4, 6 }));
        }

        [Fact]
        public void ForgettingDropsTheLabels() {
            var cache = CacheWith(4, 5);

            cache.Forget();

            Assert.Null(cache.Match(Key, new long[] { 4, 5 }));
        }

        [Fact]
        public void LabelsSerializeOwnerViewAndInternalOnlyWhenSet() {
            var plain = new AgentChangeLabel(1, "Floors", "Generic", null, false).ToJson();
            var dimension = new AgentChangeLabel(2, "Dimensions", "Linear", "Level 1", false).ToJson();
            var sketch = new AgentChangeLabel(3, "Sketch", null, null, true).ToJson();

            Assert.Null(plain["owner_view"]);
            Assert.Null(plain["internal"]);
            Assert.Equal("Level 1", dimension.Value<string>("owner_view"));
            Assert.True(sketch.Value<bool>("internal"));
        }
    }
}
