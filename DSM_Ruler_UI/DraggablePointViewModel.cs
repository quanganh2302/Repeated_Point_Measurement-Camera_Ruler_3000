using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

public class DraggablePointViewModel : INotifyPropertyChanged
{
    private double _x;
    private double _y;

    public int Index { get; set; }
    public string Label => $"Point {Index}";

    public double X
    {
        get => _x;
        set { _x = value; OnPropertyChanged(nameof(X)); }
    }

    public double Y
    {
        get => _y;
        set { _y = value; OnPropertyChanged(nameof(Y)); }
    }

    public Ellipse Ellipse { get; set; }
    public TextBlock LabelText { get; set; } // Số hiển thị trên điểm

    public event PropertyChangedEventHandler PropertyChanged;
    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
