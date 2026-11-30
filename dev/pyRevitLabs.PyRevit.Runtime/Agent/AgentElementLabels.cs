using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.Revit.DB;

namespace PyRevitLabs.PyRevit.Runtime.Agent {
    /// <summary>
    /// Reads what changed elements are from the model, for the approval prompt and the dry-run
    /// description of deleted elements.
    /// </summary>
    /// <remarks>
    /// Revit's own category flags can't tell bookkeeping from real changes: <c>&lt;Sketch&gt;</c>
    /// lines report a visible model category and Views report an internal one. Internal elements
    /// are therefore listed explicitly. Elements without a category are internal only when they
    /// are plain <see cref="Element"/>s, Revit's generic bookkeeping objects such as the AutoJoin
    /// tracker; a category-less element with its own API class, such as <see cref="DataStorage"/>
    /// or <see cref="Family"/>, is a real database change and stays visible.
    /// </remarks>
    internal static class AgentElementLabels {
        internal const string ViewTemplates = "View Templates";
        internal const string NotFound = "(not found)";

        private static readonly HashSet<long> InternalCategories = new HashSet<long> {
            (long)BuiltInCategory.OST_SketchLines,
            (long)BuiltInCategory.OST_SunStudy,
            (long)BuiltInCategory.OST_IOSSketchGrid,
        };

        public static List<AgentChangeLabel> Label(Document doc, IEnumerable<ElementId> ids) {
            return ids.Select(id => Label(doc, id)).ToList();
        }

        public static AgentChangeLabel Label(Document doc, ElementId id) {
            var value = AgentIds.ToValue(id);
            var element = doc.GetElement(id);
            if (element == null)
                return new AgentChangeLabel(value, NotFound, null, null, isInternal: false);
            return new AgentChangeLabel(value, GroupOf(element), SafeName(element), OwnerViewName(doc, element), IsInternal(element));
        }

        private static string GroupOf(Element element) {
            if (element is View view && view.IsTemplate)
                return ViewTemplates;
            return element.Category?.Name ?? element.GetType().Name;
        }

        private static bool IsInternal(Element element) {
            if (element is Sketch || element is SketchPlane)
                return true;
            if (element.Category == null)
                return element.GetType() == typeof(Element);
            return InternalCategories.Contains(AgentIds.ToValue(element.Category.Id));
        }

        private static string OwnerViewName(Document doc, Element element) {
            if (element.OwnerViewId == null || element.OwnerViewId == ElementId.InvalidElementId)
                return null;
            return SafeName(doc.GetElement(element.OwnerViewId));
        }

        private static string SafeName(Element element) {
            if (element == null)
                return null;
            try {
                return element.Name;
            }
            catch (Exception) {
                return null;
            }
        }
    }
}
