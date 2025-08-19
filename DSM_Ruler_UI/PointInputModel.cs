using System.ComponentModel;
using System.Runtime.CompilerServices;

public class PointInputModel : INotifyPropertyChanged
{
    public string Label { get; set; }

    private double _x;
    public double X
    {
        get => _x;
        set { _x = value; OnPropertyChanged(); }
    }

    private double _y;
    public double Y
    {
        get => _y;
        set { _y = value; OnPropertyChanged(); }
    }

    public PointInputModel(string label)
    {
        Label = label;
        X = 0;
        Y = 0;
    }

    public event PropertyChangedEventHandler PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
