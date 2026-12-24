using System.Linq;

namespace Kessleract {
    // KSP needs the docking state of both ports to treat them as properly docked
    public static class DockedPorts {
        public static void Restore(ProtoVessel vessel) {
            var root = vessel.protoPartSnapshots[vessel.rootIndex];
            var dockedPorts = vessel.protoPartSnapshots
                .Where(part => IsDockedToParent(part, vessel))
                .Select((port, index) => new { Port = port, ParentPort = ParentOf(port, vessel), VesselName = DockedVesselName(vessel, index) });

            foreach (var docked in dockedPorts) {
                SetDocked(docked.Port, "Docked (docker)", docked.ParentPort, docked.Port, docked.VesselName);
                SetDocked(docked.ParentPort, "Docked (dockee)", docked.Port, root, vessel.vesselName);
            }
        }

        private static string DockedVesselName(ProtoVessel vessel, int index) {
            return $"{vessel.vesselName}-{(char)('A' + index % 26)}";
        }

        private static bool IsDockedToParent(ProtoPartSnapshot part, ProtoVessel vessel) {
            var parent = ParentOf(part, vessel);
            var isRoot = part == parent;
            return !isRoot && IsPort(part) && IsPort(parent) && !IsAttachedToParent(part);
        }

        private static bool IsPort(ProtoPartSnapshot part) {
            return DockingModuleOf(part) != null;
        }

        // Unlike docked ports, parts attached in the editor refer to each other in their attach nodes.
        // KSP restores the state of ports attached that way by itself
        private static bool IsAttachedToParent(ProtoPartSnapshot part) {
            return part.srfAttachNode.partIdx == part.parentIdx
                || part.attachNodes.Any(node => node.partIdx == part.parentIdx);
        }

        private static ProtoPartSnapshot ParentOf(ProtoPartSnapshot part, ProtoVessel vessel) {
            return vessel.protoPartSnapshots[part.parentIdx];
        }

        private static ProtoPartModuleSnapshot DockingModuleOf(ProtoPartSnapshot part) {
            return part.FindModule(nameof(ModuleDockingNode));
        }

        private static void SetDocked(ProtoPartSnapshot port, string state, ProtoPartSnapshot otherPort, ProtoPartSnapshot rootAfterUndocking, string nameAfterUndocking) {
            var values = DockingModuleOf(port).moduleValues;
            values.SetValue("state", state);
            values.SetValue("dockUId", otherPort.flightID);
            values.SetValue("dockNodeIdx", otherPort.modules.IndexOf(DockingModuleOf(otherPort)));

            var vesselAfterUndocking = new DockedVesselInfo {
                name = nameAfterUndocking,
                vesselType = VesselType.Unknown,
                rootPartUId = rootAfterUndocking.flightID
            };
            vesselAfterUndocking.Save(values.AddNode("DOCKEDVESSEL"));
        }
    }
}
