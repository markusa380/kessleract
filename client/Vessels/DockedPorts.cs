using System.Linq;

namespace Kessleract {
    // KSP needs the docking state of both ports to treat them as properly docked
    public static class DockedPorts {
        public static void Restore(ProtoVessel vessel) {
            foreach (var port in vessel.protoPartSnapshots.Where(part => IsDockedToParent(part, vessel))) {
                var parentPort = ParentOf(port, vessel);
                SetDocked(port, "Docked (docker)", parentPort, port);
                SetDocked(parentPort, "Docked (dockee)", port, vessel.protoPartSnapshots[vessel.rootIndex]);
            }
        }

        // Ports connected through an attach node were built that way in the editor rather than docked. KSP detects those on load
        private static bool IsDockedToParent(ProtoPartSnapshot part, ProtoVessel vessel) {
            return DockingModuleOf(part) != null
                && DockingModuleOf(ParentOf(part, vessel)) != null
                && ParentOf(part, vessel) != part
                && part.srfAttachNode.partIdx != part.parentIdx
                && part.attachNodes.All(node => node.partIdx != part.parentIdx);
        }

        private static ProtoPartSnapshot ParentOf(ProtoPartSnapshot part, ProtoVessel vessel) {
            return vessel.protoPartSnapshots[part.parentIdx];
        }

        private static ProtoPartModuleSnapshot DockingModuleOf(ProtoPartSnapshot part) {
            return part.FindModule(nameof(ModuleDockingNode));
        }

        private static void SetDocked(ProtoPartSnapshot port, string state, ProtoPartSnapshot otherPort, ProtoPartSnapshot rootAfterUndocking) {
            var values = DockingModuleOf(port).moduleValues;
            values.SetValue("state", state);
            values.SetValue("dockUId", otherPort.flightID);
            values.SetValue("dockNodeIdx", otherPort.modules.IndexOf(DockingModuleOf(otherPort)));

            var vesselAfterUndocking = new DockedVesselInfo {
                name = FromProtobuf.AbandonedVesselName,
                vesselType = VesselType.Unknown,
                rootPartUId = rootAfterUndocking.flightID
            };
            vesselAfterUndocking.Save(values.AddNode("DOCKEDVESSEL"));
        }
    }
}
