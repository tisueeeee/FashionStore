namespace FashionStore.Models.ViewModels;

/// <summary>Settings for the shared image-upload partial (file chooser + live preview).</summary>
public class ImageUploadField
{
    /// <summary>Unique element id on the page, e.g. "productImage".</summary>
    public string Id { get; set; } = "";
    /// <summary>Form field name; must equal the IFormFile property name on the view model.</summary>
    public string Name { get; set; } = "";
    public string Label { get; set; } = "Image";
    /// <summary>Saved picture to show (web path) or null.</summary>
    public string? CurrentPath { get; set; }
    /// <summary>Form field name of the "remove" checkbox (bool property), or null for no checkbox.</summary>
    public string? RemoveName { get; set; }
    public string RemoveLabel { get; set; } = "Remove current image";
    public bool Round { get; set; }
}
