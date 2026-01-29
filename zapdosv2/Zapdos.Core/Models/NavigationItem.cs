namespace Zapdos.ViewModels;
public enum NavigationType
{
    File,
    Folder
}

public class NavigationItem
{
    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public NavigationType Type { get; set; }

    // Helper properties for UI binding
    public bool IsFolder => Type == NavigationType.Folder;
    public string IconPath => IsFolder ? "/Assets/folder_icon.png" : "/Assets/file_icon.png"; // Placeholder paths, will implement UI logic in data template
}
