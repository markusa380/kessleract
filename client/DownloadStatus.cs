using System;

namespace Kessleract {
    public abstract class DownloadStatus {
        public readonly DateTime Time = DateTime.UtcNow;

        private DownloadStatus() { }

        public sealed class Succeeded : DownloadStatus {
            public readonly int NewVesselCount;

            public Succeeded(int newVesselCount) {
                NewVesselCount = newVesselCount;
            }
        }

        public sealed class Failed : DownloadStatus {
            public readonly string Message;

            public Failed(string message) {
                Message = message;
            }
        }
    }
}
