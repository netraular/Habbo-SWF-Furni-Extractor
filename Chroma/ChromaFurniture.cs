// Path: SimpleExtractor/Chroma/ChromaFurniture.cs
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Drawing.Processing;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using Chroma.Extensions;
using Color = SixLabors.ImageSharp.Color;
using System;
using SixLabors.ImageSharp.Formats.Gif;

namespace Chroma
{
    // Class to return rendering data
    public class RenderResult
    {
        public byte[]? ImageData { get; set; }
        public Point Offset { get; set; }
    }

    /// <summary>
    /// What a consumer needs to play an animation back: the sheet's geometry,
    /// the tempo, and where the sequence sits relative to the furni's origin.
    ///
    /// The offset uses the same convention as <see cref="RenderResult.Offset"/>
    /// (and therefore renderdata.json), so an animation is anchored on a tile
    /// exactly the way a static render is.
    /// </summary>
    public class AnimationResult
    {
        public int FrameCount { get; set; }
        public int FrameWidth { get; set; }
        public int FrameHeight { get; set; }
        /// <summary>Frames per row in the sheet; the last row may be short.</summary>
        public int Columns { get; set; }
        /// <summary>How many 24 fps ticks each frame is held for.</summary>
        public int FrameRepeat { get; set; }
        public int DelayMs { get; set; }
        public Point Offset { get; set; }
    }

    public class ChromaFurniture : IDisposable
    {
        // --- PROPERTIES ---
        private readonly string _fileName;
        private readonly string _baseOutputDirectory;
        public bool IsSmallFurni { get; set; }
        public int RenderState { get; set; }
        public int RenderDirection { get; set; }
        public int ColourId { get; set; }
        public bool IsIcon { get; set; }
        public bool RenderShadows { get; set; }
        public string Sprite;
        public List<ChromaAsset> Assets;
        public Image<Rgba32> DrawingCanvas = null!;
        public int CANVAS_WIDTH = 500;
        public int CANVAS_HEIGHT = 500;
        private bool CropImage = true;
        public SortedDictionary<int, ChromaAnimation> Animations;
        public int HighestAnimationLayer;
        public int MaxStates { get; private set; }
        public string OutputDirectory => Path.Combine(_baseOutputDirectory, Sprite);
        public string OutputAssetsDirectory => Path.Combine(OutputDirectory, "assets");
        public string XmlDirectory => Path.Combine(OutputDirectory, "xml");

        private readonly Dictionary<string, XmlDocument?> _xmlCache = new();
        private readonly Dictionary<string, Image<Rgba32>> _imageCache = new();


        // --- CONSTRUCTOR & INITIALIZATION METHODS ---
        public ChromaFurniture(string inputFileName, string baseOutputDirectory, bool isSmallFurni, int renderState, int renderDirection, int colourId = -1, bool isIcon = false, bool renderShadows = true)
        {
            this._fileName = inputFileName;
            this._baseOutputDirectory = baseOutputDirectory;
            this.IsSmallFurni = isSmallFurni;
            this.Assets = new List<ChromaAsset>();
            this.RenderState = renderState;
            this.RenderDirection = renderDirection;
            this.ColourId = colourId;
            this.Sprite = Path.GetFileNameWithoutExtension(inputFileName);
            this.Animations = new SortedDictionary<int, ChromaAnimation>();
            this.IsIcon = isIcon;
            this.RenderShadows = renderShadows;
        }

        public List<int> GetAvailableColorIds()
        {
            var colorIds = new List<int>();
            var xmlData = GetCachedXml("visualization");
            if (xmlData == null) return colorIds;
            string size = IsSmallFurni ? "32" : "64";
            XmlNodeList? colorNodes = xmlData.SelectNodes($"//visualizationData/visualization[@size='{size}']/colors/color");
            
            if (colorNodes != null)
            {
                foreach (XmlNode colorNode in colorNodes)
                {
                    if (colorNode.Attributes?["id"] != null && int.TryParse(colorNode.Attributes["id"]!.InnerText, out int id))
                    {
                        colorIds.Add(id);
                    }
                }
            }
            return colorIds;
        }

        public void Run()
        {
            DrawingCanvas = new Image<Rgba32>(CANVAS_WIDTH, CANVAS_HEIGHT, Color.Transparent);
            CacheXmlFiles();
            GenerateAnimations();
            GenerateAssets();
            CacheAssetImages();
        }
        
        private void CacheXmlFiles()
        {
            _xmlCache["assets"] = FileUtil.SolveXmlFile(XmlDirectory, "assets");
            _xmlCache["visualization"] = FileUtil.SolveXmlFile(XmlDirectory, "visualization");
        }

        private XmlDocument? GetCachedXml(string name) => _xmlCache.TryGetValue(name, out var doc) ? doc : null;
        
        private void CacheAssetImages()
        {
            foreach (var asset in Assets)
            {
                if (!_imageCache.ContainsKey(asset.imageName))
                {
                    var assetPath = asset.GetImagePath();
                    if (!string.IsNullOrEmpty(assetPath) && File.Exists(assetPath))
                    {
                        _imageCache[asset.imageName] = Image.Load<Rgba32>(assetPath);
                    }
                }
            }
        }

        private void GenerateAssets()
        {
            var xmlData = GetCachedXml("assets");
            if (xmlData == null) return;
            XmlNodeList? assets = xmlData.SelectNodes("//assets/asset");
            if (assets == null) return;
            
            var visualizationXml = GetCachedXml("visualization");
            if(visualizationXml == null) return;

            foreach (XmlNode assetNode in assets)
            {
                int.TryParse(assetNode.Attributes?["x"]?.InnerText, out var x);
                int.TryParse(assetNode.Attributes?["y"]?.InnerText, out var y);
                string? imageName = assetNode.Attributes?["name"]?.InnerText;
                if (string.IsNullOrEmpty(imageName)) continue;

                string? source = assetNode.Attributes?["source"]?.InnerText;
                var chromaAsset = new ChromaAsset(this, x, y, source, imageName);

                if (chromaAsset.Parse(visualizationXml)) 
                {
                    chromaAsset.flipH = assetNode.Attributes?["flipH"]?.InnerText == "1";
                    if (imageName.Contains("_sd_")) { chromaAsset.Shadow = true; chromaAsset.Z = int.MinValue; }
                    Assets.Add(chromaAsset);
                }
            }
            HighestAnimationLayer = Assets.Count > 0 ? Assets.Max(x => x.Layer) + 1 : 0;
        }

        private string? GetLayerColorCode(int layerId)
        {
            if (ColourId == -1) return null;
            var xmlData = GetCachedXml("visualization");
            if (xmlData == null) return null;
            string sizeForColorLookup = IsIcon ? "1" : (IsSmallFurni ? "32" : "64");
            var colorNode = xmlData.SelectSingleNode($"//visualizationData/visualization[@size='{sizeForColorLookup}']/colors/color[@id='{ColourId}']/colorLayer[@id='{layerId}']");
            return colorNode?.Attributes?["color"]?.InnerText;
        }


        // --- STATIC RENDERING METHODS ---
        private List<ChromaAsset> CreateBuildQueue()
        {
            if (RenderState > MaxStates) RenderState = 0;
            var candidates = Assets.Where(x => 
                x.IsSmall == IsSmallFurni && 
                (IsIcon ? x.IsIconAsset : !x.IsIconAsset)
            ).ToList();

            var renderFrames = new List<ChromaAsset>();
            for (int layer = 0; layer < this.HighestAnimationLayer; layer++)
            {
                int frameId = 0;
                if (!IsIcon && Animations.ContainsKey(layer) && Animations[layer].States.ContainsKey(RenderState) && Animations[layer].States[RenderState].Frames.Any())
                {
                    frameId = int.Parse(Animations[layer].States[RenderState].Frames[0]);
                }
                
                var assetsForLayer = candidates.Where(a => 
                    a.Layer == layer && 
                    a.Direction == RenderDirection &&
                    a.Frame == frameId && 
                    !a.Shadow
                );

                if (!this.RenderShadows) assetsForLayer = assetsForLayer.Where(a => !a.IgnoreMouse);
                renderFrames.AddRange(assetsForLayer);
            }

            if (this.RenderShadows) renderFrames.AddRange(candidates.Where(a => a.Shadow));
            return renderFrames.OrderBy(x => x.Z).ToList();
        }

        public RenderResult? CreateImage()
        {
            var (image, offset) = RenderSingleFrame();
            if (image == null) return null;

            using (image)
            {
                return new RenderResult
                {
                    ImageData = image.ToByteArray(),
                    Offset = offset
                };
            }
        }

        private (Image<Rgba32>?, Point) RenderSingleFrame()
        {
            var buildQueue = CreateBuildQueue();
            if (buildQueue == null || buildQueue.Count == 0) return (null, Point.Empty);

            var origin = new Point(CANVAS_WIDTH / 2, CANVAS_HEIGHT / 2);
            using var canvas = new Image<Rgba32>(CANVAS_WIDTH, CANVAS_HEIGHT);

            foreach (var asset in buildQueue)
            {
                if (!_imageCache.TryGetValue(asset.imageName, out var sourceImage)) continue;
                using (var image = sourceImage.Clone())
                {
                    int finalRelativeX = asset.RelativeX;
                    if (asset.flipH) { finalRelativeX = image.Width - asset.RelativeX; }
                    var location = new Point(origin.X - finalRelativeX, origin.Y - asset.RelativeY);
                    if (asset.Alpha != -1) TintImage(image, "FFFFFF", (byte)asset.Alpha);
                    string? currentColourCode = GetLayerColorCode(asset.Layer);
                    if (currentColourCode != null) TintImage(image, currentColourCode, 255);
                    if (asset.Shadow) image.Mutate(ctx => ctx.Opacity(0.4f));
                    var blendMode = (asset.Ink == "ADD" || asset.Ink == "33") ? PixelColorBlendingMode.Add : PixelColorBlendingMode.Normal;
                    var options = new DrawingOptions { GraphicsOptions = { ColorBlendingMode = blendMode } };
                    canvas.Mutate(ctx => ctx.DrawImage(image, location, options.GraphicsOptions));
                }
            }

            Point finalOffset = Point.Empty;
            Image<Rgba32>? finalImage;

            if (CropImage)
            {
                var (trimmedImage, trimRect) = ImageUtil.TrimImage(canvas, Color.Transparent);
                finalImage = trimmedImage;
                // The new origin is the old origin's position minus what was cropped from the left and top
                finalOffset = new Point(origin.X - trimRect.X, origin.Y - trimRect.Y);
            }
            else
            {
                finalImage = canvas.Clone();
                finalOffset = origin; // If not cropped, the offset is the original origin
            }

            return (finalImage, finalOffset);
        }

        // --- ANIMATION LOGIC ---

        // Sheets are packed roughly square rather than to any fixed width.
        //
        // A single row is what the device's existing sheet convention assumes,
        // and it does not survive this library: the longest animation is 757
        // frames of 279px, which is a 211,203px strip. But capping the *width*
        // alone just moves the problem — 7 columns of that piece is 109 rows
        // and a 30,000px-tall sheet, equally undecodable.
        //
        // Squaring it minimises the larger of the two dimensions, which is the
        // one every decoder has a limit on. That piece comes out ~7,250 x
        // 7,500 instead, inside what a browser will allocate.
        //
        // It does not make a huge animation small — 757 frames is 53 Mpx
        // however it is arranged — and that remains a real cost for the device.

        /// <summary>
        /// Render the animation once and write it out as both a GIF and a sprite
        /// sheet, returning what a player needs to step through the sheet.
        ///
        /// The two outputs MUST share a canvas. Every frame is rendered untrimmed
        /// and then cropped to one master bounding box — the union of all the
        /// frames' own boxes — so frame N of the sheet and frame N of the GIF are
        /// the same pixels in the same place.
        ///
        /// That shared crop is the whole point of doing this here. Trimming each
        /// frame to its own box (which is what this used to do) throws away where
        /// the box was, and nothing downstream can put it back: the offsets exist
        /// nowhere else, and a sequence reassembled without them visibly jitters.
        /// </summary>
        public AnimationResult? GenerateAnimation(string outputGifPath, string outputSheetPath, string furniName)
        {
            var bestAnimationState = Animations.Values.SelectMany(anim => anim.States).OrderByDescending(state => state.Value.Frames.Count).FirstOrDefault();
            if (bestAnimationState.Value == null || bestAnimationState.Value.Frames.Count <= 1)
            {
                SimpleExtractor.Logger.Log($"         -> [{furniName}] Does not have valid animation sequences.");
                return null;
            }

            int animationId = bestAnimationState.Key;
            var animationSequence = bestAnimationState.Value.Frames;
            int frameRepeat = bestAnimationState.Value.FramesPerSecond > 0 ? bestAnimationState.Value.FramesPerSecond : 4;
            int frameDelay = (int)Math.Round(frameRepeat * 4.16);

            SimpleExtractor.Logger.Log($"         -> [{furniName}] Rendering anim. ID={animationId} with {animationSequence.Count} frames (speed: {frameRepeat})...");

            // One render pass feeds both outputs. This used to run twice, once
            // per output, for identical pixels.
            var fullSizeFrames = new List<Image<Rgba32>>();
            for (int i = 0; i < animationSequence.Count; i++)
            {
                var frameImage = RenderAnimationFrame(i, animationId, trim: false);
                if (frameImage != null) fullSizeFrames.Add(frameImage);
            }

            if (fullSizeFrames.Count < 2)
            {
                SimpleExtractor.Logger.Log($"         -> [{furniName}] Could not generate enough frames for the animation.");
                fullSizeFrames.ForEach(f => f.Dispose());
                return null;
            }

            var masterBoundingBox = FindBoundingBox(fullSizeFrames[0], Color.Transparent);
            for (int i = 1; i < fullSizeFrames.Count; i++)
            {
                masterBoundingBox = Rectangle.Union(masterBoundingBox, FindBoundingBox(fullSizeFrames[i], Color.Transparent));
            }

            try
            {
                WriteAnimationGif(outputGifPath, fullSizeFrames, masterBoundingBox, frameDelay);
                int columns = WriteAnimationSheet(outputSheetPath, fullSizeFrames, masterBoundingBox);

                SimpleExtractor.Logger.Log($"            -> [{furniName}] Animation saved to: {Path.GetFileName(outputGifPath)} + {Path.GetFileName(outputSheetPath)}");

                // The frames were rendered on the full canvas around a centred
                // origin, so the sequence's anchor is that origin measured from
                // the corner the master box was cropped at.
                var origin = new Point(CANVAS_WIDTH / 2, CANVAS_HEIGHT / 2);
                return new AnimationResult
                {
                    FrameCount = fullSizeFrames.Count,
                    FrameWidth = masterBoundingBox.Width,
                    FrameHeight = masterBoundingBox.Height,
                    Columns = columns,
                    FrameRepeat = frameRepeat,
                    DelayMs = (int)Math.Round(frameRepeat * 41.6),
                    Offset = new Point(origin.X - masterBoundingBox.X, origin.Y - masterBoundingBox.Y),
                };
            }
            finally
            {
                fullSizeFrames.ForEach(f => f.Dispose());
            }
        }

        private void WriteAnimationGif(string outputGifPath, List<Image<Rgba32>> fullSizeFrames, Rectangle masterBoundingBox, int frameDelay)
        {
            using var finalGif = new Image<Rgba32>(masterBoundingBox.Width, masterBoundingBox.Height);
            var gifMetadata = finalGif.Metadata.GetGifMetadata();
            gifMetadata.RepeatCount = 0;

            foreach (var fullFrame in fullSizeFrames)
            {
                using (var croppedFrame = fullFrame.Clone(ctx => ctx.Crop(masterBoundingBox)))
                {
                    var frameMetadata = croppedFrame.Frames.RootFrame.Metadata.GetGifMetadata();
                    frameMetadata.FrameDelay = frameDelay;
                    frameMetadata.DisposalMethod = GifDisposalMethod.RestoreToBackground;

                    finalGif.Frames.AddFrame(croppedFrame.Frames.RootFrame);
                }
            }

            // Drop the blank root frame the image was constructed with.
            finalGif.Frames.RemoveFrame(0);
            finalGif.SaveAsGif(outputGifPath);
        }

        /// <summary>
        /// Lay every frame into one PNG, left to right and top to bottom, and
        /// return how many went on a row. Cells are the master box, so a player
        /// steps by whole multiples of it and never has to measure anything.
        /// The grid is packed roughly square — see the note by the constants.
        /// </summary>
        private int WriteAnimationSheet(string outputSheetPath, List<Image<Rgba32>> fullSizeFrames, Rectangle masterBoundingBox)
        {
            int frameW = masterBoundingBox.Width;
            int frameH = masterBoundingBox.Height;

            // Columns that make the sheet as close to square as the cell shape
            // allows: n cells of w x h pack into a square at sqrt(n * h / w)
            // across. That minimises the larger side, which is the side every
            // decoder has a ceiling on.
            int columns = (int)Math.Round(Math.Sqrt(fullSizeFrames.Count * (double)frameH / Math.Max(1, frameW)));
            columns = Math.Clamp(columns, 1, fullSizeFrames.Count);
            int rows = (int)Math.Ceiling(fullSizeFrames.Count / (double)columns);

            using var sheet = new Image<Rgba32>(columns * frameW, rows * frameH);
            for (int i = 0; i < fullSizeFrames.Count; i++)
            {
                using var cropped = fullSizeFrames[i].Clone(ctx => ctx.Crop(masterBoundingBox));
                var at = new Point((i % columns) * frameW, (i / columns) * frameH);
                sheet.Mutate(ctx => ctx.DrawImage(cropped, at, 1f));
            }

            sheet.SaveAsPng(outputSheetPath);
            return columns;
        }

        private List<ChromaAsset> CreateBuildQueueForAnimationFrame(int timelineIndex, int animationId)
        {
            var candidates = Assets.Where(x => 
                x.IsSmall == IsSmallFurni && 
                (IsIcon ? x.IsIconAsset : !x.IsIconAsset)
            ).ToList();
            var renderFrames = new List<ChromaAsset>();

            for (int layer = 0; layer < HighestAnimationLayer; layer++)
            {
                int assetFrameId = 0;

                if (!IsIcon && Animations.ContainsKey(layer)) 
                {
                    var layerAnimations = Animations[layer];

                    if (layerAnimations.States.ContainsKey(animationId))
                    {
                        var sequence = layerAnimations.States[animationId].Frames;
                        if (sequence.Any())
                        {
                            assetFrameId = int.Parse(sequence[timelineIndex % sequence.Count]);
                        }
                    }
                    else if (layerAnimations.States.ContainsKey(RenderState) && layerAnimations.States[RenderState].Frames.Any())
                    {
                        assetFrameId = int.Parse(layerAnimations.States[RenderState].Frames[0]);
                    }
                }
                
                var assetsForLayer = candidates.Where(a => 
                    a.Layer == layer && 
                    a.Direction == RenderDirection && 
                    a.Frame == assetFrameId
                );
                
                foreach(var asset in assetsForLayer)
                {
                    if (!this.RenderShadows && asset.IgnoreMouse)
                    {
                        continue;
                    }
                    
                    if (!asset.Shadow)
                    {
                        renderFrames.Add(asset);
                    }
                }
            }
            
            if (this.RenderShadows)
            {
                renderFrames.AddRange(candidates.Where(a => a.Shadow));
            }

            return renderFrames.OrderBy(x => x.Z).ToList();
        }

        private Image<Rgba32>? RenderAnimationFrame(int timelineIndex, int animationId, bool trim = true)
        {
            var buildQueue = CreateBuildQueueForAnimationFrame(timelineIndex, animationId);
            if (buildQueue == null || buildQueue.Count == 0) return null;
            
            var origin = new Point(CANVAS_WIDTH / 2, CANVAS_HEIGHT / 2);
            
            using var canvas = new Image<Rgba32>(CANVAS_WIDTH, CANVAS_HEIGHT);

            foreach (var asset in buildQueue)
            {
                if (!_imageCache.TryGetValue(asset.imageName, out var sourceImage)) continue;

                using (var image = sourceImage.Clone())
                {
                    int finalRelativeX = asset.RelativeX;
                    if (asset.flipH) { finalRelativeX = image.Width - asset.RelativeX; }
                    var location = new Point(origin.X - finalRelativeX, origin.Y - asset.RelativeY);
                    if (asset.Alpha != -1) TintImage(image, "FFFFFF", (byte)asset.Alpha);
                    
                    string? currentColourCode = GetLayerColorCode(asset.Layer);
                    if (currentColourCode != null) TintImage(image, currentColourCode, 255);
                    
                    if (asset.Shadow) image.Mutate(ctx => ctx.Opacity(0.4f));
                    var blendMode = (asset.Ink == "ADD" || asset.Ink == "33") ? PixelColorBlendingMode.Add : PixelColorBlendingMode.Normal;
                    var options = new DrawingOptions { GraphicsOptions = { ColorBlendingMode = blendMode } };
                    canvas.Mutate(ctx => ctx.DrawImage(image, location, options.GraphicsOptions));
                }
            }
            
            if(trim)
            {
                var (trimmed, _) = ImageUtil.TrimImage(canvas, Color.Transparent);
                return trimmed;
            }
            return canvas.Clone();
        }

        private Rectangle FindBoundingBox(Image<Rgba32> image, Rgba32 trimColor)
        {
            int top = image.Height - 1, bottom = 0, left = image.Width - 1, right = 0;
            bool foundPixel = false;
            
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    if (image[x, y] != trimColor)
                    {
                        if (x < left) left = x;
                        if (x > right) right = x;
                        if (y < top) top = y;
                        if (y > bottom) bottom = y;
                        foundPixel = true;
                    }
                }
            }
            if (!foundPixel) return new Rectangle(0, 0, 1, 1);
            return new Rectangle(left, top, right - left + 1, bottom - top + 1);
        }

        private void TintImage(Image<Rgba32> image, string colourCode, byte alpha)
        {
            if (!Color.TryParseHex("#" + colourCode, out var tintColor)) return;
            image.Mutate(x => x.ProcessPixelRowsAsVector4(row =>
            {
                var newColor = tintColor.ToPixel<Rgba32>().ToVector4();
                for (int i = 0; i < row.Length; i++)
                {
                    if (row[i].W > 0)
                    {
                        row[i].X = newColor.X * row[i].X; row[i].Y = newColor.Y * row[i].Y; row[i].Z = newColor.Z * row[i].Z; row[i].W = (alpha / 255.0f) * row[i].W;
                    }
                }
            }));
        }

        private void GenerateAnimations()
        {
            var xmlData = GetCachedXml("visualization");
            if (xmlData == null) return;
            string size = IsSmallFurni ? "32" : "64";
            XmlNodeList? animations = xmlData.SelectNodes($"//visualizationData/visualization[@size='{size}']/animations/animation");
            if (animations == null || animations.Count == 0) { MaxStates = 1; return; }

            this.MaxStates = animations.Cast<XmlNode>()
                .Select(n => int.TryParse(n.Attributes?["id"]?.InnerText, out var v) ? v : 0)
                .DefaultIfEmpty(0).Max() + 1;

            foreach (XmlNode animationNode in animations)
            {
                int animId = int.TryParse(animationNode.Attributes?["id"]?.InnerText, out var parsedAnimId) ? parsedAnimId : 0;
                foreach (XmlNode layerNode in animationNode.SelectNodes("animationLayer")!)
                {
                    int layerId = int.TryParse(layerNode.Attributes?["id"]?.InnerText, out var parsedLayerId) ? parsedLayerId : 0;
                    if (!this.Animations.ContainsKey(layerId)) this.Animations.Add(layerId, new ChromaAnimation());
                    if (!this.Animations[layerId].States.ContainsKey(animId))
                    {
                        var frame = new ChromaFrame();
                        // frameRepeat may be a decimal (e.g. "1.5") in some furni; parse it culture-invariant and round.
                        if (double.TryParse(layerNode.Attributes?["frameRepeat"]?.InnerText,
                                System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var frameRepeat))
                            frame.FramesPerSecond = (int)Math.Round(frameRepeat);
                        var frameSequenceNode = layerNode.SelectSingleNode("sequence") ?? layerNode.SelectSingleNode("frameSequence");
                        if (frameSequenceNode != null)
                        {
                            foreach (XmlNode frameNode in frameSequenceNode.SelectNodes("frame")!)
                            {
                                // Skip non-numeric frame ids (some furni contain id="NaN"),
                                // otherwise the downstream int.Parse of the frame sequence throws.
                                var frameIdText = frameNode.Attributes?["id"]?.InnerText;
                                if (int.TryParse(frameIdText, out _)) frame.Frames.Add(frameIdText!);
                            }
                        }
                        this.Animations[layerId].States.Add(animId, frame);
                    }
                }
            }
        }

        public void Dispose()
        {
            foreach (var image in _imageCache.Values)
            {
                image.Dispose();
            }
            _imageCache.Clear();
            _xmlCache.Clear();
            DrawingCanvas?.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}