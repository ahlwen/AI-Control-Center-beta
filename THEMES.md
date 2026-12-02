# Personalization for Windows x64

Custom themes are stored in the themes folder alongside your settings. Built-in themes and artwork are embedded in the executable.

## Try a theme

Open Settings, then Appearance. Select a theme to see its sample, then choose **Apply theme** to use it throughout the application. The selection persists when you close and reopen it. Use the existing artwork visibility and intensity controls and Save Settings for those preferences.

## Make and share a theme

1. Select a starting theme and choose **Customize theme**. Give it a name. Use the color pickers or enter six-digit hexadecimal colors. The sample updates as you edit. A warning identifies low text contrast.
2. On the artwork tab, browse for a PNG or JPEG header or background. Choose Fit to show the whole image, Fill to cover the area with cropping, or Center to draw at the stored size. Position chooses which edge to anchor. Artwork can be removed or the original header restored. Service logs and inputs keep solid backgrounds.
3. **Apply** lets you inspect the changes in the application while the editor stays open. **Cancel** restores the previous appearance. **Reset** returns the editor to its opening values. **Save** stores and applies the custom theme. Editing a built-in creates a custom copy.
4. Use **Manage themes** to duplicate, rename, delete, export or import. Export writes one portable .acctheme file. On the receiving copy, choose Import theme, select the file, then Apply theme. Imported artwork travels with the theme. The original image files can be moved afterward.

## Theme format, version 1

An .acctheme file is a single-disk ZIP without a comment. Its root contains theme.json and optional header.png and background.png. Built-in artwork is identified by name and supplied by the application. No folders, executable content or external resource references are required. An example theme.json follows.

```json
{
  "Version": 1,
  "Name": "Slate",
  "Art": "None",
  "Mode": "Fit",
  "Position": "Center",
  "Opacity": 35,
  "Colors": {
    "Background": "#151618", "Panel": "#222326", "Input": "#101113",
    "Text": "#F2F2F2", "Muted": "#BDBEC2", "Accent": "#C4CDD8",
    "Selection": "#A3B4CA", "Meter": "#C2CED8", "Button": "#323438",
    "Border": "#505258", "Hover": "#45484E", "Disabled": "#ABAEB5"
  }
}
```

Use Lantern, Orbital, Cottage or None for Art and Center, Top, Bottom, Left or Right for Position. Opacity ranges from 0 to 100. The importer accepts up to 14 MiB per archive, 16 KiB of JSON, and 6 MiB per image. Images must be at most 8192 pixels on either axis and 12 megapixels total. Images are decoded and copied as static PNGs, reduced to 1920 pixels on the longest side when necessary. PNGs with animation or compressed text/profile metadata are rejected. Missing or damaged custom themes fall back to Arcane Workshop.

## Build the source

Run Build-Windows.ps1 in the project directory on Windows with the .NET Framework compiler installed. It writes the x64 executable and configuration to publish. Tests use disposable configurations. Native Windows message boxes, file and color pickers, scrollbars, and window chrome follow the operating system.
