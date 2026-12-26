using System.Drawing;
using System.Drawing.Imaging;
using Sanitizer.App;
using Sanitizer.Core;

namespace Sanitizer.Tests;

public class SavedScreenshotWatcherTests
{
    [Fact]
    public async Task Cleans_a_new_screenshot_file_in_place()
    {
        var folder = Directory.CreateTempSubdirectory("sanitizer").FullName;
        try
        {
            var notice = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var watcher = new SavedScreenshotWatcher(folder, () => new Detector(), (title, _) => notice.TrySetResult(title));
            var (image, boxes) = Screens.Draw(["mail {asha.rao@example.com}"]);
            var path = Path.Combine(folder, "shot.png");
            image.Save(path, ImageFormat.Png);
            Assert.Equal("Saved screenshot cleaned", await notice.Task.WaitAsync(TimeSpan.FromSeconds(20)));
            using var clean = new Bitmap(path);
            Assert.Equal(Color.Black.ToArgb(), clean.GetPixel((int)(boxes[0].X + boxes[0].Width / 2), (int)(boxes[0].Y + boxes[0].Height / 2)).ToArgb());
        }
        finally { Directory.Delete(folder, true); }
    }
}
