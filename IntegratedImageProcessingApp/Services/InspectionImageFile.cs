using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace IntegratedImageProcessingApp.Services
{
    // Immutable encoded input shared by decoders, retained displays and history.
    internal sealed class InspectionImageFile
    {
        internal readonly string OriginalPath;
        internal readonly string WorkingPath;
        private int references = 1;

        private InspectionImageFile(string originalPath, string workingPath)
        {
            OriginalPath = originalPath;
            WorkingPath = workingPath;
        }

        internal static InspectionImageFile Capture(string originalPath, Stream input, CancellationToken token)
        {
            string path = Path.Combine(Path.GetTempPath(), "inspection-image-" +
                Guid.NewGuid().ToString("N") + Path.GetExtension(originalPath));
            var file = new InspectionImageFile(originalPath, path);
            var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                {
                    byte[] buffer = new byte[128 * 1024];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        token.ThrowIfCancellationRequested();
                        output.Write(buffer, 0, count);
                    }
                }
            }
            catch
            {
                file.Release();
                throw;
            }
            return file;
        }

        internal InspectionImageFile Retain()
        {
            // Called only while the caller owns a live reference.
            Interlocked.Increment(ref references);
            return this;
        }

        internal void Release()
        {
            if (Interlocked.Decrement(ref references) != 0) return;
            try { File.Delete(WorkingPath); }
            catch (IOException error) { Trace.TraceWarning("Temporary inspection image: " + error.Message); }
            catch (UnauthorizedAccessException error) { Trace.TraceWarning("Temporary inspection image: " + error.Message); }
        }
    }
}
