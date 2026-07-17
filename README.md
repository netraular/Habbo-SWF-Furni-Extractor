# SimpleExtractor - Advanced Habbo Furniture Extractor

> **Step 2 of the [habbo-furni-asset-pipeline](https://github.com/netraular/habbo-furni-asset-pipeline).**
> Turns Habbo furni `.swf` files into ready-to-use **PNG/GIF renders** (all
> directions, colors, shadows) plus a structured `furni.json`. Also usable standalone.

SimpleExtractor is a powerful command-line tool for .NET designed to extract, process, and render Habbo Hotel furniture assets from their original SWF files. It goes beyond simple asset dumping by generating a structured `furni.json`, rendering static images in multiple directions, creating animated GIFs, and handling all color variations and shadow options automatically.

This tool is built for performance, utilizing parallel processing to handle large batches of SWF files quickly and efficiently.

![Example of rendered static furniture images with various directions, colors, and shadows](docs/images/furni_stills_showcase.png)

## Features

-   **SWF Decompilation**: Extracts all necessary XML data (`logic`, `visualization`, `assets`) and raw image assets using Flazzy.
-   **Structured JSON Output**: Parses the extracted XML files into a clean, modern `furni.json` file, perfect for use in modern web applications and game clients.
-   **Static Rendering**: Renders furniture in standard directions (0, 2, 4, 6) for a complete view.
-   **Animation Rendering**: Automatically detects the most complex animation sequence and generates high-quality animated GIFs and individual PNG frames.
-   **Full Color & Shadow Handling**: Detects all available furniture colors and renders variations for each. Also provides options to render with or without shadows.
    *Visualizing multiple color IDs for a single furniture item:*
    ![Demonstrates automatic detection and rendering of all available color IDs for a furniture item](docs/images/furni_color_variations_showcase.png)
-   **Icon Generation**: Creates a specific icon image for each furniture item and its color variations.
-   **High Performance**: Utilizes parallel processing by default to handle large batches of SWF files in a fraction of the time. A sequential mode is also available for debugging.
-   **Cross-Platform**: Built on .NET 6, it can run on Windows, macOS, and Linux.

![Example of an automatically generated furniture animation GIF](docs/images/rare_dragonlamp_animation_color_2_no_sd.gif)

## Getting Started

Follow these instructions to get the project up and running on your local machine.

### Prerequisites

-   [.NET 6.0 SDK](https://dotnet.microsoft.com/download/dotnet/6.0) or higher.

### Setup

1.  **Clone the repository:**
    ```sh
    git clone <repository-url>
    cd SimpleExtractor
    ```

2.  **Add Furniture Files:**
    -   By default, the application looks for a folder named `swfs` in the root of the project directory. Place your `.swf` files here.
    -   Alternatively, you can specify any input directory using the `--input` command-line option.

## Usage

You can run the application directly from the source code using the `dotnet run` command. This command will automatically compile and run the project in one step. The extracted files will be placed in the `output` folder by default.

```sh
# Run with default settings (input: ./swfs, output: ./output)
# The --project flag is recommended when running from the root directory.
dotnet run --project SimpleExtractor.csproj

# Run with detailed logging
dotnet run --project SimpleExtractor.csproj --verbose

# Specify custom input and output directories
dotnet run --project SimpleExtractor.csproj --input C:\MySwfs --output D:\ExtractedData

# Use short aliases for custom directories and verbose logging
dotnet run --project SimpleExtractor.csproj -i ./path/to/swfs -o ./path/to/output --verbose
```

### Command-Line Options

-   `-i, --input <path>`: Specifies the directory to read `.swf` files from. Defaults to `./swfs`.
-   `-o, --output <path>`: Specifies the root directory for all extracted files and folders. Defaults to `./output`.
-   `--verbose`: Displays all detailed logs during the extraction and rendering process. By default, only summary information is shown.
-   `--sequential`: Disables parallel processing and processes SWF files one by one. Useful for debugging or if mixed-up console logs are an issue.
-   `--help`: Shows the help message with all available options.

### Building a Standalone Executable (Optional)

If you prefer to compile the application into an executable file instead of using `dotnet run` each time, you can use the `dotnet build` command.

```sh
# Build a release version of the application
dotnet build -c Release
```

After building, you can find the executable in the `SimpleExtractor/bin/Release/net6.0/` directory and run it from there.

## Output Structure

For each `.swf` file processed, a corresponding folder is created in the specified output directory (which defaults to `output`). This folder contains all the extracted and generated assets in an organized structure:

```
📂 [output_directory]/
└── 📂 [furni_name]/
    ├── 📂 assets/
    │   └── 🖼️ [furni_name]_32_a_0_0.png
    │   └── ... (all raw png assets)
    ├── 📂 animations/
    │   ├── 📂 frames/
    │   │   └── 🖼️ [furni_name]_animation_frame_00.png
    │   │   └── ... (individual animation frames)
    │   ├── 🎬 [furni_name]_animation.gif
    │   └── ... (all animated gifs with color/shadow variations)
    ├── 📂 rendered/
    │   ├── 🖼️ [furni_name]_dir_0.png
    │   ├── 🖼️ [furni_name]_dir_0_no_sd.png
    │   └── ... (all static renders)
    ├── 📂 xml/
    │   ├── 📄 assets.xml
    │   ├── 📄 logic.xml
    │   └── 📄 visualization.xml
    ├── 📄 furni.json
    ├── 📄 renderdata.json
    └── 🖼️ [furni_name]_icon.png
    └── ... (all icons, with color variations)
```

-   **`assets/`**: Contains all the raw, individual PNG layers extracted from the SWF.
-   **`xml/`**: Contains the original data XML files (`assets.xml`, `logic.xml`, `visualization.xml`).
-   **`rendered/`**: Contains the final composed static PNG images for different directions, colors, and shadow options.
-   **`animations/`**: Contains the generated animated GIFs and a `frames/` subfolder with each frame saved as a separate PNG.
-   **`furni.json`**: A single, consolidated JSON file containing all logic, visualization, and asset data in a structured format.
-   **`renderdata.json`**: Contains the calculated X and Y offsets for each rendered static image and icon, useful for correct placement in a client.
-   **`*_icon.png`**: The generated icon for the furniture, including color variations.

## Acknowledgements

This project is heavily inspired by and based on the rendering logic from:
-   **[Quackster/Chroma](https://github.com/Quackster/Chroma)**

Another similar and excellent project in this space is:
-   **[scottstamp/FurniExtractor](https://github.com/scottstamp/FurniExtractor)**

Special thanks to the creators of these tools for paving the way.

## License

This project is licensed under the MIT License.