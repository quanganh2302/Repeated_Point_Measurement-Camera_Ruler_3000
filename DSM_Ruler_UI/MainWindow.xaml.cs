using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Flann;
using Emgu.CV.Structure;
using Emgu.CV.Util;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.Win32;
using Sick.GenIStream;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using IComponent = Sick.GenIStream.IComponent;
using PixelFormat = System.Windows.Media.PixelFormat;
using Point = System.Drawing.Point;
using WpfEllipse = System.Windows.Shapes.Ellipse;

namespace DSM_Ruler_UI
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<PointInputModel> PointInputs { get; set; }

        private ObservableCollection<DraggablePointViewModel> _pointViewModels = new ObservableCollection<DraggablePointViewModel>();
        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        private IComponent _range;

        private IComponent _reflectance;

        private IFrame _lastFrame;

        private LineMetadataList _lineMetadata;

        private static readonly string Path =
            "SICKGigEVisionTL.cti";
        private readonly CameraDiscovery _discovery =
            CameraDiscovery.CreateFromProducerFile(Path);

        public ICamera Camera { get; private set; }
        private FrameGrabber _frameGrabber;
        public bool IsStarted => _frameGrabber?.IsStarted ?? false;
        public bool IsStartable => Camera != null &&
                                   Camera.IsConnected &&
                                   !IsStarted;

        public string HoverText { get; private set; }

        public string HoverTextDetect { get; private set; }



        // EMGU Field
        private Image<Bgr, byte> image;

        public MainWindow()
        {
            InitializeComponent();

            //Bitmap bmp = BitmapFromImageSource(SensorImage.Source);
            //var image = new Image<Bgr, byte>(bmp.Width, bmp.Height);
            //Bitmap tempBitmap = bmp;
            //BitmapData data = tempBitmap.LockBits(
            //    new Rectangle(0, 0, tempBitmap.Width, tempBitmap.Height),
            //    ImageLockMode.ReadOnly,
            //    PixelFormat.Format24bppRgb);

            //image.Bytes = new byte[data.Stride * data.Height];
            //System.Runtime.InteropServices.Marshal.Copy(data.Scan0, image.Bytes, 0, image.Bytes.Length);
            //tempBitmap.UnlockBits(data);

            DataContext = this;

            bluePoints = new List<PointF>();
            blueRawPoints = new List<ValueTuple<PointF, PointF, double>>();

        }

        private void UpdateCameraStatus()
        {
            OnPropertyChanged("Camera");
            OnPropertyChanged("FrameGrabber");
            OnPropertyChanged("IsStartable");
            OnPropertyChanged("IsStarted");
        }
        private void SencorImage_MouseMove(object sender, MouseEventArgs e)
        {
            if (_range != null)
            {
                // Calculate x and y coordinates in the grabbed image
                // corresponding to the mouse pointer
                var bitmap = SensorImage.Source as BitmapSource;
                if (bitmap == null) return;

                System.Windows.Point p = e.GetPosition(SensorImage);

                int dataWidth = (int)_range.GetWidth();
                int dataHeight = (int)_range.GetDeliveredHeight();

                int x = (int)(Math.Round(p.X * dataWidth / SensorImage.ActualWidth));
                int y = (int)(Math.Round(p.Y * dataHeight / SensorImage.ActualHeight));

                if (x >= 0 && x < SensorImage.Source.Width
                           && y >= 0 && y < SensorImage.Source.Height)
                {
                    var point = _range.GetPoint((ushort)x, (ushort)y);
                    var z = Double.IsNaN(point.Z)
                        ? "missing data" : point.Z.ToString("F3");
                    // Displaying timestamp to demonstrate how to access line
                    // metadata
                    HoverText = $@"X={point.X:F3}, Y={point.Y:F3}, Z={z}," +
                                $@"  line timestamp={_lineMetadata[y].Timestamp}";
                    OnPropertyChanged("HoverText");
                }
            }
        }

        private void Connect_OnClick(object sender, RoutedEventArgs e)
        {
            DiscoveredCameraList foundCameras = _discovery.ScanForCameras();
            if (foundCameras.Count == 0)
            {
                Console.WriteLine(@"No devices found.");
                return;
            }

            // A bit contrived to exercise the reconnect method
            if (Camera == null)
            {


                Camera = _discovery.ConnectTo(foundCameras.First());
            }
            else
            {
                Camera = _discovery.Reconnect(Camera);
            }

            // Configure the camera to acquire 3D images
            Camera
                .GetCameraParameters()
                .DeviceScanType.Set(DeviceScanType.LINESCAN_3D);

            // Register to get callback if the camera is disconnected
            Camera.Disconnected += OnCameraDisconnect;
            Console.WriteLine(@"Camera connected");
            UpdateCameraStatus();
        }
        // Callback function for camera disconnect events
        private void OnCameraDisconnect(string deviceId)
        {
            Console.WriteLine(@"Camera unexpectedly disconnected");
            _frameGrabber?.Dispose();
            _frameGrabber = null;
            // It is forbidden to Dispose the ICamera object in the callback
            // function for disconnect since the object is busy dispatching
            // the disconnect callback
            Camera = null;
            UpdateCameraStatus();
        }
        private void Start_OnClick(object sender, RoutedEventArgs e)
        {
            _frameGrabber = Camera.CreateFrameGrabber();
            _frameGrabber.Start();
            // Register to get callback whenever a new frame is received from
            // the camera
            _frameGrabber.Next += ShowFrame;
            Console.WriteLine(@"Camera Started");
            UpdateCameraStatus();
        }

        private void Disconnect_OnClick(object sender, RoutedEventArgs e)
        {
            StopFrameGrabber();
            Camera?.Disconnect();
            Camera = null;
            Console.WriteLine(@"Camera disconnected");
            UpdateCameraStatus();
        }

        private void Stop_OnClick(object sender, RoutedEventArgs e)
        {
            StopFrameGrabber();
        }

        private void StopFrameGrabber()
        {
            _frameGrabber?.Stop();
            _frameGrabber?.Dispose();
            _frameGrabber = null;
            Console.WriteLine(@"Device Stopped");
            UpdateCameraStatus();
        }
        private void DispatchFrame(IFrame frame)
        {
            Console.WriteLine($"Frame {frame.GetFrameId()} grabbed");

            IComponent component;

            if (myMode == 1)
            {
                component = frame.GetRange();
            }
            else if (myMode == 2)
            {
                component = frame.GetReflectance();
            }
            else
            {
                throw new Exception("Invalid mode");
            }

            component = component.CopyUnpacked();
            var metadata = frame.GetLineMetadata();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _range = component;
                _lineMetadata = metadata;

                SensorImage.Source = BitmapSource.Create(
                    (int)_range.GetWidth(),
                    (int)_range.GetDeliveredHeight(),
                    1, 2,
                    GetPixelFormat(_range.GetBitsPerPixel()),
                    null,
                    _range.GetData(),
                    (int)_range.GetDeliveredDataSize(),
                    (int)_range.GetStride());
            }));

        }

        private void ShowFrame(GrabResult result)
        {
            result
                .IfCompleteFrame(frame =>
                {
                    _lastFrame = frame;
                    DispatchFrame(frame);
                })
                .IfIncompleteFrame(frame =>
                {
                    _lastFrame = frame;
                    DispatchFrame(frame);
                })
                .IfLostFrames((firstId, count) =>
                {
                    Console.WriteLine($"Lost {count} frames starting at {firstId}");
                });
        }



        private PixelFormat GetPixelFormat(uint bitsPerPixel)
        {
            if (bitsPerPixel == 8) return PixelFormats.Gray8;
            if (bitsPerPixel == 16) return PixelFormats.Gray16;
            throw new Exception("Only 8 and 16 bit data supported.");
        }

        private void DetectImage_MouseMove(object sender, MouseEventArgs e)
        {

            if (_range != null)
            {
                // Calculate x and y coordinates in the grabbed image
                // corresponding to the mouse pointer
                var bitmap = DetectImage.Source as BitmapSource;
                if (bitmap == null) return;

                System.Windows.Point p = e.GetPosition(DetectImage);

                int dataWidth = (int)_range.GetWidth();
                int dataHeight = (int)_range.GetDeliveredHeight();

                int x = (int)(Math.Round(p.X * dataWidth / DetectImage.ActualWidth));
                int y = (int)(Math.Round(p.Y * dataHeight / DetectImage.ActualHeight));

                //if (x >= 0 && x < DetectImage.Source.Width * 2
                //           && y >= 0 && y < DetectImage.Source.Height)
                if (x >= 0 && x < DetectImage.Source.Width 
                    && y >= 0 && y < DetectImage.Source.Height * 2)
                {
                    var point = _range.GetPoint((ushort)x, (ushort)y);
                    var z = Double.IsNaN(point.Z)
                        ? "missing data" : point.Z.ToString("F3");
                    // Displaying timestamp to demonstrate how to access line
                    // metadata
                    HoverTextDetect = $@"X={point.X:F3}, Y={point.Y:F3}, Z={z}," +
                                $@"  line timestamp={_lineMetadata[y].Timestamp}";
                    OnPropertyChanged("HoverTextDetect");
                }

            }

            if (_isDrawingLineMode && _isDraggingLine && _drawnLine != null)
            {
                System.Windows.Point current = e.GetPosition(DetectImage);
                double clampedX = Math.Max(0, Math.Min(current.X, DetectImage.ActualWidth));
                double clampedY = Math.Max(0, Math.Min(current.Y, DetectImage.ActualHeight));
                _drawnLine.X2 = clampedX;
                _drawnLine.Y2 = clampedY;
            }

        }


        int minContourArea = 500;
        int angleTolerance = 10;
        double aspectRatioMin = 0.5;
        double aspectRatioMax = 2.0;
        List<PointF> dataZPos = new List<PointF>();
        //private void Button_Click(object sender, RoutedEventArgs e)
        //{
        //    if (!PreDetect())
        //        return;
        //    if (DetectImage.Source == null)
        //        return;

        //    var bmp = BitmapFromImageSource(DetectImage.Source);
        //    image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        //    if (image == null) return;

        //    double.TryParse(txtMinContourArea.Text, out double minContourArea);
        //    double.TryParse(txtAngleTorence.Text, out double angleTolerance);
        //    try
        //    {
        //        var gray = image.Convert<Gray, byte>();
        //        var blurred = gray.SmoothGaussian(5);
        //        double thresholdValue = trkThresholds.Value;

        //        Mat binary = new Mat();
        //        CvInvoke.Threshold(blurred, binary, thresholdValue, 255, ThresholdType.Binary);
        //        var temp = binary.ToImage<Gray, byte>();

        //        VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint();
        //        CvInvoke.FindContours(temp, contours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //        var result = image.Clone();
        //        RotatedRect? bestRect = null;
        //        double maxArea = 0;

        //        for (int i = 0; i < contours.Size; i++)
        //        {
        //            double perimeter = CvInvoke.ArcLength(contours[i], true);
        //            VectorOfPoint approx = new VectorOfPoint();
        //            CvInvoke.ApproxPolyDP(contours[i], approx, 0.04 * perimeter, true);

        //            if (approx.Size == 4)
        //            {
        //                double area = CvInvoke.ContourArea(approx);
        //                if (area > maxArea)
        //                {
        //                    maxArea = area;
        //                    bestRect = CvInvoke.MinAreaRect(approx);
        //                    //CvInvoke.DrawContours(result, contours, i, new MCvScalar(0, 255, 0), 2);
        //                }
        //            }
        //        }

        //        if (bestRect.HasValue)
        //        {
        //            var rect = bestRect.Value;
        //            _lastBestRect = rect;

        //            var boxPoints = rect.GetVertices().Select(p => Point.Round(p)).ToArray();
        //            using (VectorOfPoint box = new VectorOfPoint(boxPoints))
        //            {
        //                CvInvoke.Polylines(result, box, true, new MCvScalar(0, 255, 0), 2);
        //            }

        //            var moment = CvInvoke.Moments(new VectorOfPoint(rect.GetVertices().Select(p => new Point((int)p.X, (int)p.Y)).ToArray()));
        //            float centerX = (float)(moment.M10 / moment.M00);
        //            float centerY = (float)(moment.M01 / moment.M00);
        //            PointF center = new PointF(centerX, centerY);

        //            SizeF scaledSize = new SizeF(rect.Size.Width * 0.8f, rect.Size.Height * 0.70f);
        //            RotatedRect scaledRect = new RotatedRect(center, scaledSize, rect.Angle);
        //            _lastScaledRect = scaledRect;

        //            double[] zValues = ComputeZPositionsFromRect(scaledRect);
        //            UpdateZTextBoxes(zValues);
        //        }

        //        Bitmap resultBitmap = result.ToBitmap();
        //        DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
        //            resultBitmap.GetHbitmap(),
        //            IntPtr.Zero,
        //            Int32Rect.Empty,
        //            BitmapSizeOptions.FromEmptyOptions()
        //        );
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"Detection error: {ex.Message}");
        //    }
        //}

        private async Task<Bitmap> RunPreDetectWithTimeout(BitmapSource source, int timeoutSeconds = 20)
        {
            Bitmap result = null;

            var cts = new CancellationTokenSource();
            var token = cts.Token;
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                result = await Task.Run(() =>
                {
                    if (token.IsCancellationRequested)
                        return null;

                    return PreDetect(source); // This should NOT touch UI
                }, token);
            }
            catch (OperationCanceledException)
            {
                MessageBox.Show($"Detection timed out after {timeoutSeconds} seconds.");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unexpected error: {ex.Message}");
            }
            finally
            {
                cts.Dispose();
            }

            return result;
        }



        VectorOfPoint bestContour = null;
        private Image<Bgr, byte> _beforeRotateImage;
        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            LoadingOverlay.Visibility = Visibility.Visible;

            BitmapSource sourceCopy = (SensorImage.Source as BitmapSource)?.Clone();
            sourceCopy?.Freeze();

            Bitmap resultBmp = await RunPreDetectWithTimeout(sourceCopy, timeoutSeconds: 20);

            if (resultBmp != null)
            {
                DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    resultBmp.GetHbitmap(),
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions()
                );
            }
            else
            {
                MessageBox.Show("Detection failed or returned no result.");
            }

            LoadingOverlay.Visibility = Visibility.Collapsed;

            DetectSample();

            if (bestContour != null)
            {
                RotatedRect rect = CvInvoke.MinAreaRect(bestContour);
                _lastBestRect = rect;

                double angleOffset = ComputeRotationAngleFromRect(rect);
                txtDeg.Text = angleOffset.ToString("F3");

                Image<Bgr, byte> alignedImage = RotateImageToAlignWithXAxis(_beforeRotateImage, rect);

                // Optional: update the UI
                DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    alignedImage.ToBitmap().GetHbitmap(),
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions()
                );

            }

        }


        private void DetectSample()
        {

            var bmp = BitmapFromImageSource(DetectImage.Source);
            image = BitmapExtension.ToImage<Bgr, byte>(bmp);
            if (image == null) return;

            double.TryParse(txtMinContourArea.Text, out double minContourArea);
            double.TryParse(txtAngleTorence.Text, out double angleTolerance);
            try
            {
                var gray = image.Convert<Gray, byte>();
                var blurred = gray.SmoothGaussian(5);
                //double thresholdValue = trkThresholds.Value;

                Mat binary = new Mat();
                CvInvoke.Threshold(blurred, binary, 10, 255, ThresholdType.Binary);
                var temp = binary.ToImage<Gray, byte>();

                VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint();
                CvInvoke.FindContours(temp, contours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

                var result = image.Clone();
                RotatedRect? bestRect = null;

                double maxArea = 0;

                for (int i = 0; i < contours.Size; i++)
                {
                    double perimeter = CvInvoke.ArcLength(contours[i], true);
                    VectorOfPoint approx = new VectorOfPoint();
                    CvInvoke.ApproxPolyDP(contours[i], approx, 0.02 * perimeter, true);

                    if (approx.Size == 4)
                    {
                        double area = CvInvoke.ContourArea(approx);
                        if (area > maxArea)
                        {
                            maxArea = area;
                            bestRect = CvInvoke.MinAreaRect(approx);
                            bestContour = approx;
                            CvInvoke.DrawContours(result, contours, i, new MCvScalar(0, 255, 255), 2);
                        }
                    }
                }

                if (bestContour != null)
                {

                    RotatedRect rect = CvInvoke.MinAreaRect(bestContour);
                    _lastBestRect = rect;


                    CvInvoke.Polylines(result, bestContour, true, new MCvScalar(0, 255, 255), 2);


                    var moment = CvInvoke.Moments(bestContour);
                    float centerX = (float)(moment.M10 / moment.M00);
                    float centerY = (float)(moment.M01 / moment.M00);
                    PointF center = new PointF(centerX, centerY);

                    SizeF scaledSize = new SizeF(rect.Size.Width * 0.8f, rect.Size.Height * 0.70f);
                    RotatedRect scaledRect = new RotatedRect(center, scaledSize, rect.Angle);
                    _lastScaledRect = scaledRect;

                    //double[] zValues = ComputeZPositionsFromRect(scaledRect);
                    //UpdateZTextBoxes(zValues);
                }

                _beforeRotateImage = result;

                Bitmap resultBitmap = result.ToBitmap();
                DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    resultBitmap.GetHbitmap(),
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions()
                );
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Detection error: {ex.Message}");
            }
        }

        /// <summary>
        /// Calculates the angle of rotation of a rectangle (object) relative to the X-axis.
        /// Returns an angle in the range [-90, +90] degrees.
        /// </summary>
        /// <param name="rect">The RotatedRect representing the detected object</param>
        /// <returns>The angle of tilt relative to the X-axis (in degrees)</returns>
        private double ComputeRotationAngleFromRect(RotatedRect rect)
        {
            float width = rect.Size.Width;
            float height = rect.Size.Height;
            double angle = rect.Angle;

            // If the width is less than the height, it means the long edge is vertical.
            // We adjust the angle by 90 degrees to reflect the orientation correctly.
            if (width < height)
            {
                angle += 90;
            }

            // Normalize the angle to be within the range [-90, +90]
            if (angle > 90)
                angle -= 180;
            else if (angle < -90)
                angle += 180;

            return angle;
        }
        /// <summary>
        /// Rotate the image so that the given rectangle is aligned with the X-axis.
        /// </summary>
        /// <param name="input">Input image</param>
        /// <param name="rect">Detected RotatedRect</param>
        /// <returns>Rotated image</returns>
        private Image<Bgr, byte> RotateImageToAlignWithXAxis(Image<Bgr, byte> input, RotatedRect rect)
        {
            // Step 1: Compute angle offset
            double angleOffset = ComputeRotationAngleFromRect(rect);

            // Step 2: Compute rotation matrix around the object's center
            PointF center = rect.Center;
            Mat rotationMatrix = new Mat();
            CvInvoke.GetRotationMatrix2D(center, angleOffset, 1.0, rotationMatrix);

            // Step 3: Rotate the image
            Image<Bgr, byte> rotated = new Image<Bgr, byte>(input.Size);
            CvInvoke.WarpAffine(input, rotated, rotationMatrix, input.Size, Inter.Linear, Warp.Default, BorderType.Constant, new MCvScalar(0, 0, 0));

            return rotated;
        }


        private RotatedRect? _lastBestRect = null;
        private RotatedRect? _lastScaledRect = null;

        private PointF ConvertToRangeCoordinates(PointF p)
        {
            if (image == null || _range == null)
                return p;

            float scaleX = (float)_range.GetWidth() / image.Width;
            float scaleY = (float)_range.GetDeliveredHeight() / image.Height;

            return new PointF(p.X * scaleX, p.Y * scaleY);
        }

        private PointF ConvertToImageCoordinates(PointF rangePoint)
        {
            if (_range == null || DetectImage.Source == null)
                return rangePoint;

            int rangeWidth = (int)_range.GetWidth();
            int rangeHeight = (int)_range.GetDeliveredHeight();

            double displayWidth = DetectImage.ActualWidth;
            double displayHeight = DetectImage.ActualHeight;

            float scaleX = (float)(displayWidth / rangeWidth);
            float scaleY = (float)(displayHeight / rangeHeight);

            return new PointF(rangePoint.X * scaleX, rangePoint.Y * scaleY);
        }




        private double[] ComputeZPositionsFromRect(RotatedRect scaledRect)
        {
            double[] zValues = new double[10];
            int idx = 0;

            // Góc quay
            float angleRad = (float)(scaledRect.Angle * Math.PI / 180.0);
            float ux = (float)Math.Cos(angleRad);
            float uy = (float)Math.Sin(angleRad);
            float vx = -uy;
            float vy = ux;

            // Vẽ 4 điểm vàng ở các góc
            foreach (PointF corner in scaledRect.GetVertices())
            {
                zValues[idx++] = _range != null ? ComputePeakZ_Filtered(ConvertToRangeCoordinates(corner), 15) : 0;

            }

            // Hai điểm đỏ nằm giữa 2 cạnh dài
            PointF[] pts = scaledRect.GetVertices();
            PointF pt1 = pts[0], pt2 = pts[1], pt3 = pts[2], pt4 = pts[3];
            double len1 = Math.Pow(pt1.X - pt2.X, 2) + Math.Pow(pt1.Y - pt2.Y, 2);
            double len2 = Math.Pow(pt2.X - pt3.X, 2) + Math.Pow(pt2.Y - pt3.Y, 2);

            PointF redMid1, redMid2;
            if (len1 >= len2)
            {
                redMid1 = new PointF((pt1.X + pt2.X) / 2, (pt1.Y + pt2.Y) / 2);
                redMid2 = new PointF((pt3.X + pt4.X) / 2, (pt3.Y + pt4.Y) / 2);
            }
            else
            {
                redMid1 = new PointF((pt2.X + pt3.X) / 2, (pt2.Y + pt3.Y) / 2);
                redMid2 = new PointF((pt4.X + pt1.X) / 2, (pt4.Y + pt1.Y) / 2);
            }

            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(ConvertToRangeCoordinates(redMid1)) : 0;
            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(ConvertToRangeCoordinates(redMid2)) : 0;

            // 4 điểm xanh ở cạnh ngắn
            PointF[] v = scaledRect.GetVertices();
            double lenA = Math.Pow(v[0].X - v[1].X, 2) + Math.Pow(v[0].Y - v[1].Y, 2);
            double lenB = Math.Pow(v[1].X - v[2].X, 2) + Math.Pow(v[1].Y - v[2].Y, 2);

            PointF[] shortEdge1, shortEdge2;
            if (lenA < lenB)
            {
                shortEdge1 = new[] { v[0], v[1] };
                shortEdge2 = new[] { v[2], v[3] };
            }
            else
            {
                shortEdge1 = new[] { v[1], v[2] };
                shortEdge2 = new[] { v[3], v[0] };
            }

            PointF MidOfHalf(PointF a, PointF b, float ratio)
            {
                return new PointF(a.X + (b.X - a.X) * ratio, a.Y + (b.Y - a.Y) * ratio);
            }

            PointF[] bluePoints = new[]
            {
                MidOfHalf(shortEdge1[0], shortEdge1[1], 0.25f),
                MidOfHalf(shortEdge1[0], shortEdge1[1], 0.75f),
                MidOfHalf(shortEdge2[0], shortEdge2[1], 0.25f),
                MidOfHalf(shortEdge2[0], shortEdge2[1], 0.75f)
            };

            foreach (var p in bluePoints)
            {
                zValues[idx++] = _range != null ? ComputeAverageZ(ConvertToRangeCoordinates(p), 15) : 0;
            }

            return zValues;
        }

        //    private (Image<Bgr, byte> result, double[] zValues) DrawAllSquaresAndComputeZ(RotatedRect scaledRect, RotatedRect? bestRect)
        //    {
        //        Image<Bgr, byte> result = image.Clone();

        //        double[] zValues = new double[10];
        //        int idx = 0;

        //        if (bestRect.HasValue)
        //        {
        //            Point[] outerBox = bestRect.Value.GetVertices().Select(p => Point.Round(p)).ToArray();
        //            using (VectorOfPoint outerContour = new VectorOfPoint(outerBox))
        //            {
        //                CvInvoke.Polylines(result, outerContour, true, new MCvScalar(0, 255, 0), 2);
        //            }
        //        }

        //        float angleRad = (float)(scaledRect.Angle * Math.PI / 180.0);
        //        float ux = (float)Math.Cos(angleRad);
        //        float uy = (float)Math.Sin(angleRad);
        //        float vx = -uy;
        //        float vy = ux;
        //        float halfSize = 15f;

        //        void DrawRotatedSquare(PointF squareCenter, MCvScalar color, int index = -1)
        //        {
        //            Point[] square = new Point[4];
        //            square[0] = Point.Round(new PointF(squareCenter.X - ux * halfSize - vx * halfSize, squareCenter.Y - uy * halfSize - vy * halfSize));
        //            square[1] = Point.Round(new PointF(squareCenter.X + ux * halfSize - vx * halfSize, squareCenter.Y + uy * halfSize - vy * halfSize));
        //            square[2] = Point.Round(new PointF(squareCenter.X + ux * halfSize + vx * halfSize, squareCenter.Y + uy * halfSize + vy * halfSize));
        //            square[3] = Point.Round(new PointF(squareCenter.X - ux * halfSize + vx * halfSize, squareCenter.Y - uy * halfSize + vy * halfSize));

        //            using (VectorOfPoint vp = new VectorOfPoint(square))
        //            {
        //                CvInvoke.FillConvexPoly(result, vp, color);
        //            }

        //            if (index >= 0)
        //            {
        //                CvInvoke.PutText(
        //                    result,
        //                    (index + 1).ToString(),
        //                    Point.Round(squareCenter),
        //                    FontFace.HersheySimplex,
        //                    0.6,
        //                    new MCvScalar(0, 0, 0),
        //                    2
        //                );
        //            }
        //        }

        //        // 4 điểm vàng ở 4 góc
        //        foreach (PointF corner in scaledRect.GetVertices())
        //        {
        //            DrawRotatedSquare(corner, new MCvScalar(0, 255, 255), idx); // vàng
        //            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(ConvertToRangeCoordinates(corner), 15) : 0;

        //        }

        //        // 2 điểm đỏ ở giữa cạnh dài
        //        PointF[] pts = scaledRect.GetVertices();
        //        PointF pt1 = pts[0], pt2 = pts[1], pt3 = pts[2], pt4 = pts[3];
        //        double len1 = Math.Pow(pt1.X - pt2.X, 2) + Math.Pow(pt1.Y - pt2.Y, 2);
        //        double len2 = Math.Pow(pt2.X - pt3.X, 2) + Math.Pow(pt2.Y - pt3.Y, 2);

        //        PointF redMid1, redMid2;
        //        if (len1 >= len2)
        //        {
        //            redMid1 = new PointF((pt1.X + pt2.X) / 2, (pt1.Y + pt2.Y) / 2);
        //            redMid2 = new PointF((pt3.X + pt4.X) / 2, (pt3.Y + pt4.Y) / 2);
        //        }
        //        else
        //        {
        //            redMid1 = new PointF((pt2.X + pt3.X) / 2, (pt2.Y + pt3.Y) / 2);
        //            redMid2 = new PointF((pt4.X + pt1.X) / 2, (pt4.Y + pt1.Y) / 2);
        //        }

        //        DrawRotatedSquare(redMid1, new MCvScalar(0, 0, 255), idx);
        //        zValues[idx++] = _range != null ? ComputePeakZ_Filtered(ConvertToRangeCoordinates(redMid1)) : 0;

        //        DrawRotatedSquare(redMid2, new MCvScalar(0, 0, 255), idx);
        //        zValues[idx++] = _range != null ? ComputePeakZ_Filtered(ConvertToRangeCoordinates(redMid2)) : 0;

        //        // 4 điểm xanh ở các đoạn ngắn
        //        PointF[] v = scaledRect.GetVertices();
        //        double lenA = Math.Pow(v[0].X - v[1].X, 2) + Math.Pow(v[0].Y - v[1].Y, 2);
        //        double lenB = Math.Pow(v[1].X - v[2].X, 2) + Math.Pow(v[1].Y - v[2].Y, 2);

        //        PointF[] shortEdge1, shortEdge2;
        //        if (lenA < lenB)
        //        {
        //            shortEdge1 = new[] { v[0], v[1] };
        //            shortEdge2 = new[] { v[2], v[3] };
        //        }
        //        else
        //        {
        //            shortEdge1 = new[] { v[1], v[2] };
        //            shortEdge2 = new[] { v[3], v[0] };
        //        }

        //        PointF MidOfHalf(PointF a, PointF b, float ratio)
        //        {
        //            return new PointF(a.X + (b.X - a.X) * ratio, a.Y + (b.Y - a.Y) * ratio);
        //        }

        //        PointF[] bluePoints = new[]
        //        {
        //    MidOfHalf(shortEdge1[0], shortEdge1[1], 0.25f),
        //    MidOfHalf(shortEdge1[0], shortEdge1[1], 0.75f),
        //    MidOfHalf(shortEdge2[0], shortEdge2[1], 0.25f),
        //    MidOfHalf(shortEdge2[0], shortEdge2[1], 0.75f)
        //};

        //        foreach (var p in bluePoints)
        //        {
        //            DrawRotatedSquare(p, new MCvScalar(255, 0, 0), idx);
        //            zValues[idx++] = _range != null ? ComputeAverageZ(ConvertToRangeCoordinates(p), 15) : 0;
        //        }

        //        return (result, zValues);
        //    }


        public struct PlaneEquation
        {
            public double A, B, C, D;

            public PlaneEquation(double a, double b, double c, double d)
            {
                A = a; B = b; C = c; D = d;
            }
        }

        private (Image<Bgr, byte> result, double[] zValues) DrawAllCircleAndComputeZ(VectorOfPoint bestContour)
        {
            Image<Bgr, byte> result = image.Clone();
            double[] zValues = new double[10];
            double[] originalZ = new double[10];

            bluePoints.Clear();
            blueRawPoints.Clear();

            // === Scale contour bằng bounding box và hệ số scale ===
            VectorOfPoint scaledContourInt = ScaleContour(bestContour, 0.73f);
            Point[] scaledPoints = scaledContourInt.ToArray();
            VectorOfPointF scaledContour = new VectorOfPointF(scaledPoints.Select(p => new PointF(p.X, p.Y)).ToArray());

            // === Vẽ contour gốc (màu xanh lá) ===
            CvInvoke.Polylines(result, bestContour, true, new MCvScalar(0, 255, 0), 4);

            // === Vẽ contour đã thu nhỏ (màu vàng) ===
            CvInvoke.Polylines(result, scaledContourInt, true, new MCvScalar(0, 255, 255), 2);

            // === Tính toán hình chữ nhật xoay từ contour đã scale ===
            RotatedRect scaledRect = CvInvoke.MinAreaRect(scaledContour);
            var corners = scaledRect.GetVertices();

            var sortedCorners = corners.OrderBy(p => p.Y).ThenBy(p => p.X).ToArray();
            PointF topLeft = sortedCorners[0].X < sortedCorners[1].X ? sortedCorners[0] : sortedCorners[1];
            PointF topRight = sortedCorners[0].X > sortedCorners[1].X ? sortedCorners[0] : sortedCorners[1];
            PointF bottomLeft = sortedCorners[2].X < sortedCorners[3].X ? sortedCorners[2] : sortedCorners[3];
            PointF bottomRight = sortedCorners[2].X > sortedCorners[3].X ? sortedCorners[2] : sortedCorners[3];

            List<(PointF p, MCvScalar color)> allPointsImg = new List<(PointF, MCvScalar)>
            {
                (topLeft, new MCvScalar(0,105,247)),        // 0
                (topRight, new MCvScalar(0,105,247)),       // 1
                (bottomRight, new MCvScalar(0,105,247)),    // 2
                (bottomLeft, new MCvScalar(0,105,247))      // 3
            };

            double lenHor = DistanceSq(topLeft, topRight);
            double lenVer = DistanceSq(topRight, bottomRight);
            PointF[] longEdge1, longEdge2, shortEdge1, shortEdge2;

            float redOffset = 0.66f;
            PointF red1, red2;

            if (lenHor >= lenVer)
            {
                longEdge1 = new[] { topLeft, topRight };
                longEdge2 = new[] { bottomLeft, bottomRight };
                shortEdge1 = new[] { topRight, bottomRight };
                shortEdge2 = new[] { bottomLeft, topLeft };
            }
            else
            {
                longEdge1 = new[] { topRight, bottomRight };
                longEdge2 = new[] { topLeft, bottomLeft };
                shortEdge1 = new[] { topLeft, topRight };
                shortEdge2 = new[] { bottomRight, bottomLeft };
            }

            red1 = MidRatio(longEdge1[0], longEdge1[1], redOffset);
            red2 = MidRatio(longEdge2[0], longEdge2[1], redOffset);
            allPointsImg.Add((red1, new MCvScalar(0, 0, 255))); // 4
            allPointsImg.Add((red2, new MCvScalar(0, 0, 255))); // 5

            PointF[] bluePointsImg =
            {
                MidRatio(shortEdge1[0], shortEdge1[1], 0.25f),    // 6
                MidRatio(shortEdge1[0], shortEdge1[1], 0.85f),    // 7
                MidRatio(shortEdge2[0], shortEdge2[1], 0.15f),    // 8
                MidRatio(shortEdge2[0], shortEdge2[1], 0.75f),    // 9
            };

            allPointsImg.AddRange(bluePointsImg.Select(bp => (bp, new MCvScalar(255, 0, 0))));


            foreach (var p in bluePointsImg)
            {
                var rangeP = ConvertToRangeCoordinates(p);
                double z = _range != null ? ComputeAverageZ(rangeP, 15) : 0;

                blueRawPoints.Add((p, rangeP, z));
                bluePoints.Add(p);
            }

            PlaneEquation plane = new PlaneEquation();
            double zFlat = 0;
            bool planeComputed = false;

            if (blueRawPoints.Count == 4)
            {
                plane = FitPlaneFrom4Points(blueRawPoints.Select(p => (p.rangePos, p.z)).ToList());
                zFlat = blueRawPoints.Average(p => p.z);
                planeComputed = true;
            }

            for (int i = 0; i < allPointsImg.Count; i++)
            {
                double z, zPlane;

                if (i >= 6 && i <= 9)
                {
                    // Dùng lại Z đã tính từ trước
                    var blue = blueRawPoints[i - 6];
                    z = blue.z;
                    zValues[i] = z;
                }
                else
                {
                    var imgPt = allPointsImg[i].p;
                    var rangePt = ConvertToRangeCoordinates(imgPt);
                    z = _range != null ? ComputePeakZ_Filtered(rangePt, 15) : 0;
                    //zPlane = planeComputed
                    //    ? -(plane.A * rangePt.X + plane.B * rangePt.Y + plane.D) / plane.C
                    //    : 0;
                    //zValues[i] = planeComputed ? z - (zPlane - zFlat) : z;

                    zValues[i] = z;

                }
            }


            // Vẽ các điểm với số thứ tự cố định
            for (int i = 0; i < allPointsImg.Count; i++)
            {
                DrawCircleWithIndex(result, allPointsImg[i].p, allPointsImg[i].color, i);
            }

            return (result, zValues);
        }

        private VectorOfPointF ShrinkContourByMorphology(VectorOfPoint contour, float shrinkWidthPercent, float shrinkHeightPercent)
        {
            VectorOfPointF result = new VectorOfPointF();
            Mat mask = null;
            Mat erodedMask = null;
            Mat kernelWidth = null;
            Mat kernelHeight = null;
            Mat hierarchy = null;
            VectorOfVectorOfPoint newContours = null;

            try
            {
                Point[] pts = contour.ToArray();

                if (pts.Length < 3)
                {
                    return result;
                }

                // Lấy RotatedRect để tính kích thước thực của contour
                RotatedRect rotatedRect = CvInvoke.MinAreaRect(contour);

                // Kích thước thực của contour (width và height)
                float actualWidth = rotatedRect.Size.Width;
                float actualHeight = rotatedRect.Size.Height;

                Console.WriteLine($"Contour dimensions: Width={actualWidth:F1}, Height={actualHeight:F1}");

                // Tính khoảng cách thu nhỏ theo phần trăm
                // shrinkWidthPercent = 80% nghĩa là thu nhỏ 20% = khoảng cách mỗi bên là 10%
                float shrinkDistanceWidth = actualWidth * (100f - shrinkWidthPercent) / 200f;  // chia 200 vì thu nhỏ từ 2 bên
                float shrinkDistanceHeight = actualHeight * (100f - shrinkHeightPercent) / 200f;

                Console.WriteLine($"Shrink distances: Width={shrinkDistanceWidth:F1}px ({(100f - shrinkWidthPercent) / 2f:F1}%), Height={shrinkDistanceHeight:F1}px ({(100f - shrinkHeightPercent) / 2f:F1}%)");

                // Convert sang pixel erosion size (minimum 1)
                int erosionWidth = Math.Max(1, (int)Math.Round(shrinkDistanceWidth));
                int erosionHeight = Math.Max(1, (int)Math.Round(shrinkDistanceHeight));

                Console.WriteLine($"Erosion sizes: Width={erosionWidth}px, Height={erosionHeight}px");

                // Tạo mask kích thước ảnh gốc
                mask = Mat.Zeros(image.Rows, image.Cols, DepthType.Cv8U, 1);

                // Vẽ contour lên mask
                using (VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint())
                {
                    contours.Push(new VectorOfPoint(pts));
                    CvInvoke.FillPoly(mask, contours, new MCvScalar(255));
                }

                // Tạo kernel hình chữ nhật với kích thước tương ứng
                kernelWidth = CvInvoke.GetStructuringElement(
                    ElementShape.Rectangle,
                    new System.Drawing.Size(erosionWidth * 2 + 1, 1),
                    new System.Drawing.Point(erosionWidth, 0)
                );

                kernelHeight = CvInvoke.GetStructuringElement(
                    ElementShape.Rectangle,
                    new System.Drawing.Size(1, erosionHeight * 2 + 1),
                    new System.Drawing.Point(0, erosionHeight)
                );

                // Thực hiện erosion theo 2 bước: width trước, height sau
                Mat tempMask = new Mat();
                CvInvoke.Erode(mask, tempMask, kernelWidth, new System.Drawing.Point(-1, -1), 1, BorderType.Constant, new MCvScalar(0));

                erodedMask = new Mat();
                CvInvoke.Erode(tempMask, erodedMask, kernelHeight, new System.Drawing.Point(-1, -1), 1, BorderType.Constant, new MCvScalar(0));

                tempMask.Dispose();

                // Tìm contour mới
                newContours = new VectorOfVectorOfPoint();
                hierarchy = new Mat();
                CvInvoke.FindContours(erodedMask, newContours, hierarchy, RetrType.External, ChainApproxMethod.ChainApproxSimple);

                if (newContours.Size > 0)
                {
                    // Tìm contour có diện tích lớn nhất
                    int bestIndex = 0;
                    double maxArea = 0;

                    for (int i = 0; i < newContours.Size; i++)
                    {
                        double area = CvInvoke.ContourArea(newContours[i]);
                        if (area > maxArea)
                        {
                            maxArea = area;
                            bestIndex = i;
                        }
                    }

                    // Chuyển đổi sang PointF
                    Point[] bestContour = newContours[bestIndex].ToArray();
                    PointF[] resultPoints = bestContour.Select(p => new PointF(p.X, p.Y)).ToArray();
                    result.Push(resultPoints);

                    // Kiểm tra kết quả
                    RotatedRect newRect = CvInvoke.MinAreaRect(new VectorOfPoint(bestContour));
                    Console.WriteLine($"Result dimensions: Width={newRect.Size.Width:F1}, Height={newRect.Size.Height:F1}");
                    Console.WriteLine($"Actual shrink: Width={100 * (actualWidth - newRect.Size.Width) / actualWidth:F1}%, Height={100 * (actualHeight - newRect.Size.Height) / actualHeight:F1}%");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ShrinkContourByMorphology: {ex.Message}");
            }
            finally
            {
                // Cleanup
                mask?.Dispose();
                erodedMask?.Dispose();
                kernelWidth?.Dispose();
                kernelHeight?.Dispose();
                hierarchy?.Dispose();
                newContours?.Dispose();
            }

            return result;
        }


        private VectorOfPointF ShrinkContourByGeometric(VectorOfPoint contour, float shrinkWidthPercent, float shrinkHeightPercent)
        {
            VectorOfPointF result = new VectorOfPointF();

            try
            {
                Point[] pts = contour.ToArray();

                if (pts.Length < 3)
                {
                    return result;
                }

                // Lấy RotatedRect để tính kích thước và hướng
                RotatedRect rotatedRect = CvInvoke.MinAreaRect(contour);
                PointF center = rotatedRect.Center;
                float angle = rotatedRect.Angle;

                // Kích thước gốc
                float originalWidth = rotatedRect.Size.Width;
                float originalHeight = rotatedRect.Size.Height;

                Console.WriteLine($"Original dimensions: Width={originalWidth:F1}, Height={originalHeight:F1}, Angle={angle:F1}°");

                // Kích thước mới theo phần trăm
                float newWidth = originalWidth * shrinkWidthPercent / 100f;
                float newHeight = originalHeight * shrinkHeightPercent / 100f;

                Console.WriteLine($"Target dimensions: Width={newWidth:F1} ({shrinkWidthPercent}%), Height={newHeight:F1} ({shrinkHeightPercent}%)");

                // Tạo RotatedRect mới với kích thước thu nhỏ
                RotatedRect newRotatedRect = new RotatedRect(center, new SizeF(newWidth, newHeight), angle);

                // Lấy 4 góc của rectangle mới
                PointF[] newCorners = newRotatedRect.GetVertices();

                // Chuyển đổi sang PointF array và push vào result
                result.Push(newCorners);

                Console.WriteLine($"Result: 4 corners generated");

                // Verify kết quả
                RotatedRect verifyRect = CvInvoke.MinAreaRect(new VectorOfPointF(newCorners));
                Console.WriteLine($"Verification: Width={verifyRect.Size.Width:F1}, Height={verifyRect.Size.Height:F1}");

            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ShrinkContourByGeometric: {ex.Message}");
            }

            return result;
        }

        private VectorOfPointF ShrinkContourByOffset(VectorOfPoint contour, float shrinkWidthPercent, float shrinkHeightPercent)
        {
            VectorOfPointF result = new VectorOfPointF();

            try
            {
                Point[] pts = contour.ToArray();

                if (pts.Length < 3)
                {
                    return result;
                }

                // Tính kích thước gốc
                RotatedRect rotatedRect = CvInvoke.MinAreaRect(contour);
                float originalWidth = rotatedRect.Size.Width;
                float originalHeight = rotatedRect.Size.Height;
                PointF center = rotatedRect.Center;

                // Tính offset distance
                float offsetWidth = originalWidth * (100f - shrinkWidthPercent) / 200f; // chia 200 vì offset từ 2 bên
                float offsetHeight = originalHeight * (100f - shrinkHeightPercent) / 200f;

                Console.WriteLine($"Offset distances: Width={offsetWidth:F1}px, Height={offsetHeight:F1}px");

                // Convert points to PointF và offset về center
                PointF[] ptsF = pts.Select(p => new PointF(p.X, p.Y)).ToArray();

                // Scale từ center
                float scaleX = shrinkWidthPercent / 100f;
                float scaleY = shrinkHeightPercent / 100f;

                PointF[] scaledPts = ptsF.Select(p => new PointF(
                    center.X + (p.X - center.X) * scaleX,
                    center.Y + (p.Y - center.Y) * scaleY
                )).ToArray();

                result.Push(scaledPts);

                // Verify
                RotatedRect verifyRect = CvInvoke.MinAreaRect(new VectorOfPointF(scaledPts));
                Console.WriteLine($"Scaled result: Width={verifyRect.Size.Width:F1}, Height={verifyRect.Size.Height:F1}");

            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ShrinkContourByOffset: {ex.Message}");
            }

            return result;
        }

        private VectorOfPoint ScaleContour(VectorOfPoint contour, float scale)
        {
            var pts = contour.ToArray();
            if (pts.Length == 0) return new VectorOfPoint();

            System.Drawing.Rectangle boundingBox = CvInvoke.BoundingRectangle(contour);
            Point offset = new Point(-boundingBox.X, -boundingBox.Y);

            // Dịch về gốc
            Point[] translated = pts.Select(p => new Point(p.X + offset.X, p.Y + offset.Y)).ToArray();

            // Scale (dùng PointF để chính xác hơn)
            PointF[] scaledF = translated.Select(p => new PointF(p.X * scale, p.Y * scale)).ToArray();

            // Tính lại bounding box mới
            float minX = scaledF.Min(p => p.X);
            float maxX = scaledF.Max(p => p.X);
            float minY = scaledF.Min(p => p.Y);
            float maxY = scaledF.Max(p => p.Y);
            float scaledWidth = maxX - minX;
            float scaledHeight = maxY - minY;

            // Tính offset để canh giữa lại
            PointF finalOffset = new PointF(
                (boundingBox.Width - scaledWidth) / 2 - offset.X,
                (boundingBox.Height - scaledHeight) / 2 - offset.Y
            );

            // Dịch về vị trí ban đầu
            Point[] final = scaledF.Select(p => new Point(
                (int)(p.X + finalOffset.X),
                (int)(p.Y + finalOffset.Y)
            )).ToArray();

            return new VectorOfPoint(final);
        }



        //private VectorOfPointF ShrinkContourByMorphology(VectorOfPoint contour, float shrinkWidthPercent, float shrinkHeightPercent)
        //{
        //    VectorOfPointF result = new VectorOfPointF();
        //    Mat mask = null;
        //    Mat erodedMask = null;
        //    Mat kernelWidth = null;
        //    Mat kernelHeight = null;
        //    Mat hierarchy = null;
        //    VectorOfVectorOfPoint newContours = null;

        //    try
        //    {
        //        Point[] pts = contour.ToArray();

        //        if (pts.Length < 3)
        //        {
        //            return result;
        //        }

        //        // Tính toán erosion size riêng biệt cho width và height
        //        RotatedRect rotatedRect = CvInvoke.MinAreaRect(contour);

        //        // Tính erosion distance dựa trên kích thước thực của contour
        //        float actualWidth = rotatedRect.Size.Width;
        //        float actualHeight = rotatedRect.Size.Height;

        //        int erosionWidth = Math.Max(1, (int)(actualWidth * (100f - shrinkWidthPercent) / 200f));
        //        int erosionHeight = Math.Max(1, (int)(actualHeight * (100f - shrinkHeightPercent) / 200f));

        //        // Tạo mask kích thước ảnh gốc
        //        mask = Mat.Zeros(image.Rows, image.Cols, DepthType.Cv8U, 1);

        //        // Vẽ contour lên mask
        //        using (VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint())
        //        {
        //            contours.Push(new VectorOfPoint(pts));
        //            CvInvoke.FillPoly(mask, contours, new MCvScalar(255));
        //        }

        //        // Tạo kernel hình chữ nhật với kích thước khác nhau cho width và height
        //        kernelWidth = CvInvoke.GetStructuringElement(
        //            ElementShape.Rectangle,
        //            new System.Drawing.Size(erosionWidth * 2 + 1, 1),
        //            new System.Drawing.Point(erosionWidth, 0)
        //        );

        //        kernelHeight = CvInvoke.GetStructuringElement(
        //            ElementShape.Rectangle,
        //            new System.Drawing.Size(1, erosionHeight * 2 + 1),
        //            new System.Drawing.Point(0, erosionHeight)
        //        );

        //        // Thực hiện erosion theo 2 bước: width trước, height sau
        //        Mat tempMask = new Mat();
        //        CvInvoke.Erode(mask, tempMask, kernelWidth, new System.Drawing.Point(-1, -1), 1, BorderType.Constant, new MCvScalar(0));

        //        erodedMask = new Mat();
        //        CvInvoke.Erode(tempMask, erodedMask, kernelHeight, new System.Drawing.Point(-1, -1), 1, BorderType.Constant, new MCvScalar(0));

        //        tempMask.Dispose();

        //        // Tìm contour mới
        //        newContours = new VectorOfVectorOfPoint();
        //        hierarchy = new Mat();
        //        CvInvoke.FindContours(erodedMask, newContours, hierarchy, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //        if (newContours.Size > 0)
        //        {
        //            // Tìm contour có diện tích lớn nhất
        //            int bestIndex = 0;
        //            double maxArea = 0;

        //            for (int i = 0; i < newContours.Size; i++)
        //            {
        //                double area = CvInvoke.ContourArea(newContours[i]);
        //                if (area > maxArea)
        //                {
        //                    maxArea = area;
        //                    bestIndex = i;
        //                }
        //            }

        //            // Chuyển đổi sang PointF
        //            Point[] bestContour = newContours[bestIndex].ToArray();
        //            PointF[] resultPoints = bestContour.Select(p => new PointF(p.X, p.Y)).ToArray();
        //            result.Push(resultPoints);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        // Log error nếu cần
        //        Console.WriteLine($"Error in ShrinkContourByMorphology: {ex.Message}");
        //    }
        //    finally
        //    {
        //        // Cleanup
        //        mask?.Dispose();
        //        erodedMask?.Dispose();
        //        kernelWidth?.Dispose();
        //        kernelHeight?.Dispose();
        //        hierarchy?.Dispose();
        //        newContours?.Dispose();
        //    }

        //    return result;
        //}



        private void DrawCircleWithIndex(Image<Bgr, byte> img, PointF pos, MCvScalar color, int index)
        {
            CvInvoke.Circle(img, Point.Round(pos), 20, color, -1);

            string text = (index + 1).ToString();
            int baseline = 0;
            var size = CvInvoke.GetTextSize(text, FontFace.HersheySimplex, 0.6, 2, ref baseline);
            var textPos = new Point((int)(pos.X - size.Width / 2), (int)(pos.Y + size.Height / 2));
            CvInvoke.PutText(img, text, textPos, FontFace.HersheySimplex, 0.6, new MCvScalar(255, 255, 255), 2);
        }

        private PointF GetZBasePoint(int i, RotatedRect rect)
        {
            var v = rect.GetVertices();
            if (i < 4) return v[i];
            switch (i)
            {
                case 4: return MidPoint(v[0], v[1]);
                case 5: return MidPoint(v[2], v[3]);
                case 6: return MidRatio(v[0], v[1], 0.25f);
                case 7: return MidRatio(v[0], v[1], 0.75f);
                case 8: return MidRatio(v[2], v[3], 0.25f);
                case 9: return MidRatio(v[2], v[3], 0.75f);
                default: return v[0];
            }
        }
        //private VectorOfPoint ScaleContour(VectorOfPoint contour, float scaleFactor)
        //{
        //    var moment = CvInvoke.Moments(contour);
        //    float cx = (float)(moment.M10 / moment.M00);
        //    float cy = (float)(moment.M01 / moment.M00);
        //    PointF center = new PointF(cx, cy);

        //    Point[] points = contour.ToArray();
        //    Point[] scaledPoints = new Point[points.Length];

        //    for (int i = 0; i < points.Length; i++)
        //    {
        //        float dx = points[i].X - center.X;
        //        float dy = points[i].Y - center.Y;

        //        scaledPoints[i] = new Point(
        //            (int)(center.X + dx * 0.7),
        //            (int)(center.Y + dy * 0.8)
        //        );
        //    }

        //    return new VectorOfPoint(scaledPoints);
        //}


        private List<(PointF imagePos, PointF rangePos, double z)> blueRawPoints = new List<(PointF imagePos, PointF rangePos, double z)>();
        private List<PointF> bluePoints = new List<PointF>();
        private PointF ConvertToRangeCoordinatesFromIndex(int index, RotatedRect rect)
        {
            if (index < 4)
                return ConvertToRangeCoordinates(rect.GetVertices()[index]);

            if (index == 4)
                return ConvertToRangeCoordinates(MidPoint(rect.GetVertices()[0], rect.GetVertices()[1]));

            if (index == 5)
                return ConvertToRangeCoordinates(MidPoint(rect.GetVertices()[2], rect.GetVertices()[3]));

            if (index >= 6 && index <= 9)
                return blueRawPoints[index - 6].rangePos;

            throw new ArgumentOutOfRangeException();
        }



        private PointF MidPoint(PointF a, PointF b)
        {
            return new PointF((a.X + b.X) / 2f, (a.Y + b.Y) / 2f);
        }

        private double DistanceSq(PointF a, PointF b)
        {
            return Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2);
        }

        private PointF MidRatio(PointF a, PointF b, float ratio)
        {
            return new PointF(
                a.X + (b.X - a.X) * ratio,
                a.Y + (b.Y - a.Y) * ratio
            );
        }
        public class PlaneModel
        {
            public double A, B, C, D;

            public PlaneModel(double a, double b, double c, double d)
            {
                A = a; B = b; C = c; D = d;
            }

            // Điều chỉnh Z theo mặt phẳng nghiêng
            public double AdjustZ(double x, double y, double measuredZ)
            {
                // Tính Z dựa trên mặt phẳng: ax + by + cz + d = 0 → z = -(ax + by + d)/c
                double flatZ = -(A * x + B * y + D) / C;
                double dz = measuredZ - flatZ;
                return dz;
            }
        }
        private PlaneEquation FitPlaneFrom4Points(List<(PointF pt, double z)> points)
        {
            if (points.Count != 4)
                throw new ArgumentException("Exactly 4 points are required.");

            var matA = new Matrix<double>(4, 3);
            var matB = new Matrix<double>(4, 1);

            for (int i = 0; i < 4; i++)
            {
                matA[i, 0] = points[i].pt.X;
                matA[i, 1] = points[i].pt.Y;
                matA[i, 2] = 1;
                matB[i, 0] = points[i].z;
            }

            Matrix<double> matX = new Matrix<double>(3, 1);
            CvInvoke.Solve(matA, matB, matX, DecompMethod.Svd);

            return new PlaneEquation(matX[0, 0], matX[1, 0], -1, matX[2, 0]);
        }



        //private void DetectObjectWithZFiltering()
        //{
        //    if (!PreDetect())
        //        return;
        //    if (DetectImage.Source == null || _lastFrame == null)
        //        return;

        //    var componentDetect = _lastFrame.GetRange();

        //    var bmp = BitmapFromImageSource(DetectImage.Source);
        //    var image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        //    if (image == null) return;

        //    // Đọc ngưỡng Z từ UI
        //    double.TryParse(txtZMin.Text, out double zMin);
        //    double.TryParse(txtZMax.Text, out double zMax);

        //    var gray = image.Convert<Gray, byte>();
        //    var blurred = gray.SmoothGaussian(5);
        //    CvInvoke.Threshold(blurred, blurred, trkThresholds.Value, 255, ThresholdType.Binary);

        //    VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint();
        //    CvInvoke.FindContours(blurred, contours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //    RotatedRect? bestRect = null;
        //    double maxArea = 0;

        //    for (int i = 0; i < contours.Size; i++)
        //    {
        //        var approx = new VectorOfPoint();
        //        CvInvoke.ApproxPolyDP(contours[i], approx, 0.04 * CvInvoke.ArcLength(contours[i], true), true);
        //        if (approx.Size == 4)
        //        {
        //            double area = CvInvoke.ContourArea(approx);
        //            if (area > maxArea)
        //            {
        //                maxArea = area;
        //                bestRect = CvInvoke.MinAreaRect(approx);
        //            }
        //        }
        //    }

        //    if (!bestRect.HasValue)
        //    {
        //        MessageBox.Show("Không tìm thấy vật thể");
        //        return;
        //    }

        //    // Step 1: Lấy bounding box vùng scaledRect
        //    var rect = bestRect.Value;
        //    SizeF scaledSize = new SizeF(rect.Size.Width * 0.8f, rect.Size.Height * 0.73f);
        //    RotatedRect scaledRect = new RotatedRect(rect.Center, scaledSize, rect.Angle);
        //    PointF[] vertices = scaledRect.GetVertices();
        //    float minX = vertices.Min(p => p.X);
        //    float maxX = vertices.Max(p => p.X);
        //    float minY = vertices.Min(p => p.Y);
        //    float maxY = vertices.Max(p => p.Y);

        //    System.Drawing.Rectangle roi = new System.Drawing.Rectangle(
        //        (int)Math.Floor(minX),
        //        (int)Math.Floor(minY),
        //        (int)Math.Ceiling(maxX - minX),
        //        (int)Math.Ceiling(maxY - minY)
        //    );


        //    // Step 2: Tạo mask Z hợp lệ bằng Image<Gray, byte>
        //    Image<Gray, byte> maskImg = new Image<Gray, byte>(roi.Width, roi.Height);
        //    maskImg.SetZero(); // Khởi tạo toàn bộ bằng 0

        //    for (int y = 0; y < roi.Height; y++)
        //    {
        //        for (int x = 0; x < roi.Width; x++)
        //        {
        //            int px = roi.X + x;
        //            int py = roi.Y + y;

        //            if (px < 0 || py < 0 || px >= componentDetect.GetWidth() || py >= componentDetect.GetDeliveredHeight())
        //                continue;

        //            var p = componentDetect.GetPoint((ushort)px, (ushort)py);
        //            if (!double.IsNaN(p.Z) && p.Z >= zMin && p.Z <= zMax)
        //            {
        //                maskImg.Data[y, x, 0] = 255; // điểm hợp lệ
        //            }
        //        }
        //    }

        //    // Nếu cần chuyển về Mat để dùng tiếp với các hàm CvInvoke
        //    Mat mask = maskImg.Mat;


        //    // Step 3: Lọc contour từ mask
        //    VectorOfVectorOfPoint zContours = new VectorOfVectorOfPoint();
        //    CvInvoke.FindContours(mask, zContours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //    if (zContours.Size == 0)
        //    {
        //        MessageBox.Show("Không có contour hợp lệ trong vùng Z");
        //        return;
        //    }

        //    // Step 4: Vẽ và đánh dấu
        //    var result = image.Clone();
        //    for (int i = 0; i < zContours.Size; i++)
        //    {
        //        using (VectorOfPoint vp = zContours[i])
        //        {
        //            CvInvoke.DrawContours(result, zContours, i, new MCvScalar(0, 255, 0), 2);
        //        }
        //    }

        //    // Step 5: Hiển thị điểm Z nếu muốn
        //    PointF[] points = scaledRect.GetVertices();
        //    for (int i = 0; i < points.Length; i++)
        //    {
        //        Point pt = Point.Round(points[i]);
        //        CvInvoke.Circle(result, pt, 4, new MCvScalar(0, 255, 255), -1);

        //        // Lấy Z đúng bằng cách scale từ UI → raw:
        //        double? z = GetZFromUIPoint(points[i], SensorImage, componentDetect);
        //        if (z.HasValue)
        //        {
        //            CvInvoke.PutText(result, $"{z.Value:F1}", pt, FontFace.HersheySimplex, 0.4, new MCvScalar(0, 0, 255), 1);
        //        }
        //    }

        //    // Step 6: Gán lại ảnh kết quả
        //    Bitmap resultBitmap = result.ToBitmap();
        //    DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
        //        resultBitmap.GetHbitmap(),
        //        IntPtr.Zero,
        //        Int32Rect.Empty,
        //        BitmapSizeOptions.FromEmptyOptions()
        //    );
        //}

        private double? GetZFromUIPoint(PointF uiPoint, System.Windows.Controls.Image uiImage, IComponent component)
        {
            if (component == null || uiImage.Source == null)
                return null;

            int dataWidth = (int)component.GetWidth();
            int dataHeight = (int)component.GetDeliveredHeight();

            double xScale = dataWidth / uiImage.ActualWidth;
            double yScale = dataHeight / uiImage.ActualHeight;

            int x = (int)Math.Round(uiPoint.X * xScale);
            int y = (int)Math.Round(uiPoint.Y * yScale);

            if (x < 0 || y < 0 || x >= dataWidth || y >= dataHeight)
                return null;

            var point = component.GetPoint((ushort)x, (ushort)y);
            return double.IsNaN(point.Z) ? (double?)null : point.Z;
        }


        #region button demo
        //private void Button_Click(object sender, RoutedEventArgs e)
        //{
        //    var bmp = BitmapFromImageSource(SensorImage.Source);
        //    image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        //    if (image == null)
        //    {

        //        return;
        //    }
        //    try
        //    {
        //        Mat gray = new Mat();
        //        CvInvoke.CvtColor(image, gray, ColorConversion.Bgr2Gray);

        //        Mat mask = new Mat();
        //        CvInvoke.InRange(gray, new ScalarArray(16), new ScalarArray(255), mask);

        //        Mat noShadow = new Mat();
        //        gray.CopyTo(noShadow, mask);

        //        Mat blurred = new Mat();
        //        CvInvoke.GaussianBlur(noShadow, blurred, new System.Drawing.Size(5, 5), 0);

        //        Mat binary = new Mat();
        //        CvInvoke.AdaptiveThreshold(
        //            blurred, binary, 255,
        //            AdaptiveThresholdType.MeanC,
        //            ThresholdType.BinaryInv,
        //            15, 5);

        //        VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint();
        //        CvInvoke.FindContours(binary, contours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //        var result = image.Clone();
        //        RotatedRect? bestRect = null;
        //        double bestDistance = double.MaxValue;

        //        for (int i = 0; i < contours.Size; i++)
        //        {
        //            var contour = contours[i];
        //            double area = CvInvoke.ContourArea(contour);
        //            if (area < 1000) continue;

        //            Rectangle bounding = CvInvoke.BoundingRectangle(contour);
        //            double extent = area / (bounding.Width * bounding.Height);
        //            if (extent < 0.7) continue;

        //            VectorOfPoint approx = new VectorOfPoint();
        //            double peri = CvInvoke.ArcLength(contour, true);
        //            CvInvoke.ApproxPolyDP(contour, approx, 0.04 * peri, true);

        //            if (approx.Size == 4)
        //            {
        //                RotatedRect rect = CvInvoke.MinAreaRect(approx);
        //                double w = rect.Size.Width;
        //                double h = rect.Size.Height;
        //                double ratio = w > h ? w / h : h / w;
        //                if (ratio < 1.5 || ratio > 3.5) continue;
        //                double rectArea = w * h;
        //                if (rectArea > image.Width * image.Height * 0.8) continue;

        //                PointF imageCenter = new PointF(image.Width / 2f, image.Height / 2f);
        //                double dx = rect.Center.X - imageCenter.X;
        //                double dy = rect.Center.Y - imageCenter.Y;
        //                double dist = Math.Sqrt(dx * dx + dy * dy);

        //                if (dist < bestDistance)
        //                {
        //                    bestDistance = dist;
        //                    bestRect = rect;
        //                }
        //            }
        //        }

        //        if (bestRect.HasValue)
        //        {
        //            var rect = bestRect.Value;

        //            // Draw rectangle
        //            PointF[] pts0 = rect.GetVertices();
        //            Point[] intPts = Array.ConvertAll(pts0, p => Point.Round(p));

        //            // Create black background with only the detected area visible
        //            Mat maskDraw = new Mat(result.Size, DepthType.Cv8U, 1);
        //            maskDraw.SetTo(new MCvScalar(0));
        //            using (VectorOfPoint vp = new VectorOfPoint(intPts))
        //                CvInvoke.FillConvexPoly(maskDraw, vp, new MCvScalar(255));

        //            Mat resultMasked = new Mat();
        //            CvInvoke.BitwiseAnd(result, result, resultMasked, maskDraw);

        //            for (int i = 0; i < 4; i++)
        //                CvInvoke.Line(resultMasked, intPts[i], intPts[(i + 1) % 4], new MCvScalar(0, 255, 0), 2);

        //            // Continue with Z logic like before
        //            var moment = CvInvoke.Moments(new VectorOfPoint(intPts));
        //            float centerX = (float)(moment.M10 / moment.M00);
        //            float centerY = (float)(moment.M01 / moment.M00);
        //            PointF center = new PointF(centerX, centerY);

        //            SizeF scaledSize = new SizeF(rect.Size.Width * 0.85f, rect.Size.Height * 0.85f);
        //            RotatedRect scaledRect = new RotatedRect(center, scaledSize, rect.Angle);

        //            float angleRad = (float)(scaledRect.Angle * Math.PI / 180.0);
        //            float ux = (float)Math.Cos(angleRad);
        //            float uy = (float)Math.Sin(angleRad);
        //            float vx = -uy;
        //            float vy = ux;
        //            float halfSize = 2.5f;

        //            void DrawRotatedSquare(PointF squareCenter, MCvScalar color)
        //            {
        //                Point[] square = new Point[4];
        //                square[0] = Point.Round(new PointF(squareCenter.X - ux * halfSize - vx * halfSize, squareCenter.Y - uy * halfSize - vy * halfSize));
        //                square[1] = Point.Round(new PointF(squareCenter.X + ux * halfSize - vx * halfSize, squareCenter.Y + uy * halfSize - vy * halfSize));
        //                square[2] = Point.Round(new PointF(squareCenter.X + ux * halfSize + vx * halfSize, squareCenter.Y + uy * halfSize + vy * halfSize));
        //                square[3] = Point.Round(new PointF(squareCenter.X - ux * halfSize + vx * halfSize, squareCenter.Y - uy * halfSize + vy * halfSize));
        //                using (VectorOfPoint vp = new VectorOfPoint(square))
        //                {
        //                    CvInvoke.FillConvexPoly(resultMasked, vp, color);
        //                }
        //            }

        //            double[] zValues = new double[10];
        //            int idx = 0;

        //            foreach (PointF corner in scaledRect.GetVertices())
        //            {
        //                DrawRotatedSquare(corner, new MCvScalar(0, 255, 255)); // Yellow
        //                zValues[idx++] = _range != null ? ComputePeakZ_Filtered(corner, radius: 2) : 0;
        //            }

        //            PointF[] pts = scaledRect.GetVertices();
        //            PointF pt1 = pts[0], pt2 = pts[1], pt3 = pts[2], pt4 = pts[3];
        //            double len1 = Math.Pow(pt1.X - pt2.X, 2) + Math.Pow(pt1.Y - pt2.Y, 2);
        //            double len2 = Math.Pow(pt2.X - pt3.X, 2) + Math.Pow(pt2.Y - pt3.Y, 2);

        //            PointF redMid1, redMid2;
        //            if (len1 >= len2)
        //            {
        //                redMid1 = new PointF((pt1.X + pt2.X) / 2, (pt1.Y + pt2.Y) / 2);
        //                redMid2 = new PointF((pt3.X + pt4.X) / 2, (pt3.Y + pt4.Y) / 2);
        //            }
        //            else
        //            {
        //                redMid1 = new PointF((pt2.X + pt3.X) / 2, (pt2.Y + pt3.Y) / 2);
        //                redMid2 = new PointF((pt4.X + pt1.X) / 2, (pt4.Y + pt1.Y) / 2);
        //            }

        //            DrawRotatedSquare(redMid1, new MCvScalar(0, 0, 255));
        //            DrawRotatedSquare(redMid2, new MCvScalar(0, 0, 255));
        //            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(redMid1) : 0;
        //            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(redMid2) : 0;

        //            PointF[] v = scaledRect.GetVertices();
        //            double lenA = Math.Pow(v[0].X - v[1].X, 2) + Math.Pow(v[0].Y - v[1].Y, 2);
        //            double lenB = Math.Pow(v[1].X - v[2].X, 2) + Math.Pow(v[1].Y - v[2].Y, 2);

        //            PointF[] shortEdge1, shortEdge2;
        //            if (lenA < lenB)
        //            {
        //                shortEdge1 = new[] { v[0], v[1] };
        //                shortEdge2 = new[] { v[2], v[3] };
        //            }
        //            else
        //            {
        //                shortEdge1 = new[] { v[1], v[2] };
        //                shortEdge2 = new[] { v[3], v[0] };
        //            }

        //            PointF MidOfHalf(PointF a, PointF b, float ratio)
        //            {
        //                return new PointF(a.X + (b.X - a.X) * ratio, a.Y + (b.Y - a.Y) * ratio);
        //            }

        //            PointF[] bluePoints = new[]
        //            {
        //        MidOfHalf(shortEdge1[0], shortEdge1[1], 0.25f),
        //        MidOfHalf(shortEdge1[0], shortEdge1[1], 0.75f),
        //        MidOfHalf(shortEdge2[0], shortEdge2[1], 0.25f),
        //        MidOfHalf(shortEdge2[0], shortEdge2[1], 0.75f)
        //    };

        //            foreach (var p in bluePoints)
        //            {
        //                DrawRotatedSquare(p, new MCvScalar(255, 0, 0));
        //                zValues[idx++] = _range != null ? ComputeAverageZ(p) : 0;
        //            }

        //            UpdateZTextBoxes(zValues);

        //            Bitmap finalBmp = resultMasked.ToBitmap();
        //            DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
        //                finalBmp.GetHbitmap(),
        //                IntPtr.Zero,
        //                Int32Rect.Empty,
        //                BitmapSizeOptions.FromEmptyOptions()
        //            );
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"Detection error: {ex.Message}");
        //    }
        //}


        //private void Button_Click(object sender, RoutedEventArgs e)
        //{
        //    PreDetect();
        //    if (DetectImage.Source == null)
        //    {
        //        return;
        //    }

        //    var bmp = BitmapFromImageSource(DetectImage.Source);
        //    image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        //    if (image == null) return;

        //    double.TryParse(txtMinContourArea.Text, out double minContourArea);
        //    double.TryParse(txtAngleTorence.Text, out double angleTolerance);
        //    double.TryParse(txtMinAspectRatio.Text, out double aspectRatioMin);
        //    double.TryParse(txtMaxAspectRatio.Text, out double aspectRatioMax);

        //    try
        //    {
        //        var gray = image.Convert<Gray, byte>();
        //        var blurred = gray.SmoothGaussian(5);
        //        double thresholdValue = trkThresholds.Value;

        //        Mat binary = new Mat();
        //        CvInvoke.Threshold(blurred, binary, thresholdValue, 255, ThresholdType.Binary);
        //        var temp = binary.ToImage<Gray, byte>();

        //        VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint();
        //        CvInvoke.FindContours(temp, contours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //        var result = image.Clone();
        //        RotatedRect? bestRect = null;
        //        double maxArea = 0;

        //        Console.WriteLine($"Contours found: {contours.Size}");

        //        for (int i = 0; i < contours.Size; i++)
        //        {
        //            double perimeter = CvInvoke.ArcLength(contours[i], true);
        //            VectorOfPoint approx = new VectorOfPoint();
        //            CvInvoke.ApproxPolyDP(contours[i], approx, 0.04 * perimeter, true);

        //            if (approx.Size != 4)
        //            {
        //                Console.WriteLine($"Contour {i} skipped: not a 4-sided polygon (size={approx.Size})");
        //                continue;
        //            }

        //            double area = CvInvoke.ContourArea(approx);
        //            if (area < minContourArea)
        //            {
        //                Console.WriteLine($"Contour {i} skipped: area too small ({area:F2})");
        //                continue;
        //            }

        //            RotatedRect rect = CvInvoke.MinAreaRect(approx);
        //            double w = rect.Size.Width;
        //            double h = rect.Size.Height;

        //            if (w <= 1 || h <= 1)
        //            {
        //                Console.WriteLine($"Contour {i} skipped: invalid rect size w={w}, h={h}");
        //                continue;
        //            }

        //            double aspect = w > h ? w / h : h / w;
        //            if (aspect < aspectRatioMin || aspect > aspectRatioMax)
        //            {
        //                Console.WriteLine($"Contour {i} skipped: aspect ratio {aspect:F2} out of range [{aspectRatioMin}, {aspectRatioMax}]");
        //                continue;
        //            }

        //            Console.WriteLine($"Contour {i} accepted: area={area:F2}, aspect={aspect:F2}");

        //            if (area > maxArea)
        //            {
        //                maxArea = area;
        //                bestRect = rect;
        //                CvInvoke.DrawContours(result, contours, i, new MCvScalar(0, 255, 0), 2);
        //                Console.WriteLine($"→ Updated bestRect at Contour {i} with area {area:F2}");
        //            }
        //        }


        //        if (bestRect.HasValue)
        //        {
        //            var rect = bestRect.Value;

        //            var moment = CvInvoke.Moments(new VectorOfPoint(rect.GetVertices().Select(p => new Point((int)p.X, (int)p.Y)).ToArray()));
        //            float centerX = (float)(moment.M10 / moment.M00);
        //            float centerY = (float)(moment.M01 / moment.M00);
        //            PointF center = new PointF(centerX, centerY);

        //            SizeF scaledSize = new SizeF(rect.Size.Width * 0.85f, rect.Size.Height * 0.85f);
        //            RotatedRect scaledRect = new RotatedRect(center, scaledSize, rect.Angle);

        //            float angleRad = (float)(scaledRect.Angle * Math.PI / 180.0);
        //            float ux = (float)Math.Cos(angleRad);
        //            float uy = (float)Math.Sin(angleRad);
        //            float vx = -uy;
        //            float vy = ux;
        //            float halfSize = 2.5f;

        //            void DrawRotatedSquare(PointF squareCenter, MCvScalar color)
        //            {
        //                Point[] square = new Point[4];
        //                square[0] = Point.Round(new PointF(squareCenter.X - ux * halfSize - vx * halfSize, squareCenter.Y - uy * halfSize - vy * halfSize));
        //                square[1] = Point.Round(new PointF(squareCenter.X + ux * halfSize - vx * halfSize, squareCenter.Y + uy * halfSize - vy * halfSize));
        //                square[2] = Point.Round(new PointF(squareCenter.X + ux * halfSize + vx * halfSize, squareCenter.Y + uy * halfSize + vy * halfSize));
        //                square[3] = Point.Round(new PointF(squareCenter.X - ux * halfSize + vx * halfSize, squareCenter.Y - uy * halfSize + vy * halfSize));

        //                using (VectorOfPoint vp = new VectorOfPoint(square))
        //                {
        //                    CvInvoke.FillConvexPoly(result, vp, color);
        //                }
        //            }

        //            double[] zValues = new double[10];
        //            int idx = 0;

        //            foreach (PointF corner in scaledRect.GetVertices())
        //            {
        //                DrawRotatedSquare(corner, new MCvScalar(0, 255, 255)); // Yellow
        //                zValues[idx++] = _range != null ? ComputePeakZ_Filtered(corner, radius: 2) : 0;
        //            }

        //            PointF[] pts = scaledRect.GetVertices();
        //            PointF pt1 = pts[0], pt2 = pts[1], pt3 = pts[2], pt4 = pts[3];
        //            double len1 = Math.Pow(pt1.X - pt2.X, 2) + Math.Pow(pt1.Y - pt2.Y, 2);
        //            double len2 = Math.Pow(pt2.X - pt3.X, 2) + Math.Pow(pt2.Y - pt3.Y, 2);

        //            PointF redMid1, redMid2;
        //            if (len1 >= len2)
        //            {
        //                redMid1 = new PointF((pt1.X + pt2.X) / 2, (pt1.Y + pt2.Y) / 2);
        //                redMid2 = new PointF((pt3.X + pt4.X) / 2, (pt3.Y + pt4.Y) / 2);
        //            }
        //            else
        //            {
        //                redMid1 = new PointF((pt2.X + pt3.X) / 2, (pt2.Y + pt3.Y) / 2);
        //                redMid2 = new PointF((pt4.X + pt1.X) / 2, (pt4.Y + pt1.Y) / 2);
        //            }

        //            DrawRotatedSquare(redMid1, new MCvScalar(0, 0, 255));
        //            DrawRotatedSquare(redMid2, new MCvScalar(0, 0, 255));
        //            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(redMid1) : 0;
        //            zValues[idx++] = _range != null ? ComputePeakZ_Filtered(redMid2) : 0;

        //            PointF[] v = scaledRect.GetVertices();
        //            double lenA = Math.Pow(v[0].X - v[1].X, 2) + Math.Pow(v[0].Y - v[1].Y, 2);
        //            double lenB = Math.Pow(v[1].X - v[2].X, 2) + Math.Pow(v[1].Y - v[2].Y, 2);

        //            PointF[] shortEdge1, shortEdge2;
        //            if (lenA < lenB)
        //            {
        //                shortEdge1 = new[] { v[0], v[1] };
        //                shortEdge2 = new[] { v[2], v[3] };
        //            }
        //            else
        //            {
        //                shortEdge1 = new[] { v[1], v[2] };
        //                shortEdge2 = new[] { v[3], v[0] };
        //            }

        //            PointF MidOfHalf(PointF a, PointF b, float ratio)
        //            {
        //                return new PointF(a.X + (b.X - a.X) * ratio, a.Y + (b.Y - a.Y) * ratio);
        //            }

        //            PointF[] bluePoints = new[]
        //            {
        //        MidOfHalf(shortEdge1[0], shortEdge1[1], 0.25f),
        //        MidOfHalf(shortEdge1[0], shortEdge1[1], 0.75f),
        //        MidOfHalf(shortEdge2[0], shortEdge2[1], 0.25f),
        //        MidOfHalf(shortEdge2[0], shortEdge2[1], 0.75f)
        //    };

        //            foreach (var p in bluePoints)
        //            {
        //                DrawRotatedSquare(p, new MCvScalar(255, 0, 0));
        //                zValues[idx++] = _range != null ? ComputeAverageZ(p) : 0;
        //            }

        //            UpdateZTextBoxes(zValues);
        //        }

        //        Bitmap resultBitmap = result.ToBitmap();
        //        DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
        //            resultBitmap.GetHbitmap(),
        //            IntPtr.Zero,
        //            Int32Rect.Empty,
        //            BitmapSizeOptions.FromEmptyOptions()
        //        );
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"Detection error: {ex.Message}");
        //    }
        //}

        #endregion
        //private bool PreDetect()
        //{

        //    var bmp = BFISForPreDetect(SensorImage.Source);
        //    image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        //    if (image == null) return false;
        //    double thresholdValue = trkThresholds.Value;
        //    try
        //    {
        //        Mat gray = new Mat();
        //        CvInvoke.CvtColor(image, gray, ColorConversion.Bgr2Gray);

        //        Mat mask = new Mat();
        //        CvInvoke.InRange(gray, new ScalarArray(thresholdValue), new ScalarArray(255), mask);

        //        Mat noShadow = new Mat();
        //        gray.CopyTo(noShadow, mask);

        //        Mat blurred = new Mat();
        //        CvInvoke.GaussianBlur(noShadow, blurred, new System.Drawing.Size(5, 5), 0);

        //        Mat binary = new Mat();
        //        CvInvoke.AdaptiveThreshold(
        //            blurred, binary, 255,
        //            AdaptiveThresholdType.MeanC,
        //            ThresholdType.BinaryInv,
        //            15, 5);

        //        VectorOfVectorOfPoint contours = new VectorOfVectorOfPoint();
        //        CvInvoke.FindContours(binary, contours, null, RetrType.External, ChainApproxMethod.ChainApproxSimple);

        //        var result = image.Clone();
        //        RotatedRect? bestRect = null;
        //        double bestDistance = double.MaxValue;
        //        Console.WriteLine(contours.Size);
        //        for (int i = 0; i < contours.Size; i++)
        //        {
        //            var contour = contours[i];
        //            double area = CvInvoke.ContourArea(contour);
        //            if (area < 1000) continue;

        //            System.Drawing.Rectangle bounding = CvInvoke.BoundingRectangle(contour);
        //            double extent = area / (bounding.Width * bounding.Height);
        //            if (extent < 0.7) continue;

        //            VectorOfPoint approx = new VectorOfPoint();
        //            double peri = CvInvoke.ArcLength(contour, true);
        //            CvInvoke.ApproxPolyDP(contour, approx, 0.04 * peri, true);

        //            if (approx.Size == 4)
        //            {
        //                RotatedRect rect = CvInvoke.MinAreaRect(approx);
        //                double w = rect.Size.Width;
        //                double h = rect.Size.Height;
        //                double ratio = w > h ? w / h : h / w;
        //                if (ratio < 1.5 || ratio > 3.5) continue;
        //                double rectArea = w * h;
        //                if (rectArea > image.Width * image.Height * 0.8) continue;

        //                PointF imageCenter = new PointF(image.Width / 2f, image.Height / 2f);
        //                double dx = rect.Center.X - imageCenter.X;
        //                double dy = rect.Center.Y - imageCenter.Y;
        //                double dist = Math.Sqrt(dx * dx + dy * dy);

        //                if (dist < bestDistance)
        //                {
        //                    bestDistance = dist;
        //                    bestRect = rect;
        //                }
        //            }
        //        }

        //        if (bestRect.HasValue)
        //        {
        //            var rect = bestRect.Value;

        //            // Draw rectangle
        //            PointF[] pts0 = rect.GetVertices();
        //            Point[] intPts = Array.ConvertAll(pts0, p => Point.Round(p));


        //            // Create black background with only the detected area visible
        //            Mat maskDraw = new Mat(result.Size, DepthType.Cv8U, 1);
        //            maskDraw.SetTo(new MCvScalar(0));
        //            using (VectorOfPoint vp = new VectorOfPoint(intPts))
        //                CvInvoke.FillConvexPoly(maskDraw, vp, new MCvScalar(255));

        //            Mat resultMasked = new Mat();
        //            CvInvoke.BitwiseAnd(result, result, resultMasked, maskDraw);

        //            Bitmap finalBmp = resultMasked.ToBitmap();
        //            DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
        //                finalBmp.GetHbitmap(),
        //                IntPtr.Zero,
        //                Int32Rect.Empty,
        //                BitmapSizeOptions.FromEmptyOptions()
        //            );
        //            Console.WriteLine($"Threshold value: {thresholdValue}");
        //            return true;
        //        }
        //        else
        //        {
        //            return false;
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"Detection error: {ex.Message}");
        //        return false;
        //    }
        //}


        //private bool PreDetect()
        //{
        //    var bmp = BFISForPreDetect(SensorImage.Source);
        //    image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        //    if (image == null) return false;

        //    try
        //    {
        //        int width = image.Width;
        //        int height = image.Height;

        //        for (int y = 0; y < image.Height; y++)
        //        {
        //            for (int x = 0; x < image.Width; x++)
        //            {
        //                PointF p = new PointF(x, y);

        //                PointF rangeCoord = ConvertToRangeCoordinates(p);

        //                int rx = (int)Math.Round(rangeCoord.X);
        //                int ry = (int)Math.Round(rangeCoord.Y);

        //                if (rx >= 0 && ry >= 0 &&
        //                    rx < _range.GetWidth() &&
        //                    ry < _range.GetDeliveredHeight())
        //                {
        //                    var point = _range.GetPoint((ushort)rx, (ushort)ry);
        //                    if (double.IsNaN(point.Z) || point.Z < 500)
        //                    {
        //                        image[y, x] = new Bgr(0, 0, 0); 
        //                    }
        //                }
        //            }
        //        }



        //        Bitmap finalBmp = image.ToBitmap();
        //        DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
        //            finalBmp.GetHbitmap(),
        //            IntPtr.Zero,
        //            Int32Rect.Empty,
        //            BitmapSizeOptions.FromEmptyOptions()
        //        );

        //        return true;
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"Tô màu thất bại: {ex.Message}");
        //        return false;
        //    }
        //}


        private Bitmap PreDetect(BitmapSource source)
        {
            try
            {
                var bmp = BFISForPreDetect(source); // This should accept BitmapSource
                image = BitmapExtension.ToImage<Bgr, byte>(bmp);
                if (image == null) return null;

                int width = image.Width;
                int height = image.Height;

                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        PointF p = new PointF(x, y);
                        PointF rangeCoord = ConvertToRangeCoordinates(p);

                        int rx = (int)Math.Round(rangeCoord.X);
                        int ry = (int)Math.Round(rangeCoord.Y);

                        if (rx >= 0 && ry >= 0 &&
                            rx < _range.GetWidth() &&
                            ry < _range.GetDeliveredHeight())
                        {
                            var point = _range.GetPoint((ushort)rx, (ushort)ry);
                            if (double.IsNaN(point.Z) || point.Z < 460)
                            {
                                image[y, x] = new Bgr(0, 0, 0);
                            }
                        }
                    }
                }

                return image.ToBitmap(); // return the result to update UI outside
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    MessageBox.Show($"PreDetect failed: {ex.Message}");
                });
                return null;
            }
        }

        private double ComputeAverageZ(PointF center, int radius = 15, bool useCircle = true)
        {

            List<double> zList = new List<double>();
            int x0 = (int)Math.Round(center.X);
            int y0 = (int)Math.Round(center.Y);

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = x0 + dx;
                    int y = y0 + dy;

                    if (x < 0 || y < 0 || x >= _range.GetWidth() || y >= _range.GetDeliveredHeight())
                        continue;

                    if (useCircle && dx * dx + dy * dy > radius * radius)
                        continue;

                    var p = _range.GetPoint((ushort)x, (ushort)y);
                    if (!double.IsNaN(p.Z) && p.Z > 0)
                    {
                        zList.Add(p.Z);
                    }
                }
            }

            // Compute mean
            double mean = zList.Average();

            // Compute standard deviation
            double stdDev = Math.Sqrt(zList.Average(z => Math.Pow(z - mean, 2)));

            // Remove outliers: keep values within ±1.5 * stdDev
            var filtered = zList.Where(z => Math.Abs(z - mean) <= 1.5 * stdDev).ToList();

            if (filtered.Count == 0) return double.NaN;

            return filtered.Average();
        }

        private double ComputePeakZ_Filtered(PointF center, int radius = 5, bool useCircle = true, double stdDevThreshold = 2.0)
        {
            List<double> zList = new List<double>();
            int x0 = (int)Math.Round(center.X);
            int y0 = (int)Math.Round(center.Y);
            int radiusSquared = radius * radius;

            int width = (int)_range.GetWidth();
            int height = (int)_range.GetDeliveredHeight();

            for (int dy = -radius; dy <= radius; dy++)
            {
                int y = y0 + dy;
                if (y < 0 || y >= height) continue;

                for (int dx = -radius; dx <= radius; dx++)
                {
                    int x = x0 + dx;
                    if (x < 0 || x >= width) continue;

                    if (useCircle && dx * dx + dy * dy > radiusSquared)
                        continue;

                    var p = _range.GetPoint((ushort)x, (ushort)y);
                    if (!double.IsNaN(p.Z) && p.Z > 0)
                    {
                        zList.Add(p.Z);
                    }
                }
            }

            if (zList.Count == 0)
                return double.NaN;


            zList.Sort();
            double median = zList[zList.Count / 2];


            double mean = zList.Average();
            double variance = zList.Sum(z => (z - mean) * (z - mean)) / zList.Count;
            double stdDev = Math.Sqrt(variance);


            List<double> filtered = zList.Where(z => Math.Abs(z - median) <= stdDevThreshold * stdDev).ToList();
            if (filtered.Count == 0)
                return median;

            return filtered.Max();
        }


        private double[] _lastZValues = new double[10];
        private double[] _lastZValuesForMedian;

        private void UpdateZTextBoxes(double[] zValues)
        {
            if (zValues.Length != 10) return;

            _lastZValues = zValues; // Save for CSV export

            txtPos1.Text = $"Position 1: {zValues[0]:F3}";
            txtPos2.Text = $"Position 2: {zValues[1]:F3}";
            txtPos3.Text = $"Position 3: {zValues[2]:F3}";
            txtPos4.Text = $"Position 4: {zValues[3]:F3}";
            txtPos5.Text = $"Position 5: {zValues[4]:F3}";
            txtPos6.Text = $"Position 6: {zValues[5]:F3}";
            txtPos7.Text = $"Position 7: {zValues[6]:F3}";
            txtPos8.Text = $"Position 8: {zValues[7]:F3}";
            txtPos9.Text = $"Position 9: {zValues[8]:F3}";
            txtPos10.Text = $"Position 10: {zValues[9]:F3}";
        }

        // EMGU Logic

        private async void ButtonDebug_Click(object sender, RoutedEventArgs e)
        {
            LoadingOverlay.Visibility = Visibility.Visible;

            BitmapSource safeCopy = (SensorImage.Source as BitmapSource)?.Clone();
            safeCopy?.Freeze(); // make it safe for background threads

            Bitmap result = null;

            await Task.Run(() =>
            {
                result = PreDetect(safeCopy);
            });

            LoadingOverlay.Visibility = Visibility.Collapsed;

            if (result != null)
            {
                DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    result.GetHbitmap(),
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions()
                );
            }
            else
            {
                MessageBox.Show("PreDetect failed or returned no image.");
            }
        }
        //public Bitmap BitmapFromImageSource(ImageSource imageSource)
        //{
        //    var bitmapSource = imageSource as BitmapSource;
        //    if (bitmapSource == null)
        //        return null;

        //    using (MemoryStream outStream = new MemoryStream())
        //    {
        //        BitmapEncoder encoder = new BmpBitmapEncoder();
        //        encoder.Frames.Add(BitmapFrame.Create(bitmapSource));
        //        encoder.Save(outStream);
        //        using (var tempBmp = new Bitmap(outStream))
        //        {
        //            return new Bitmap(tempBmp); // return a copy
        //        }
        //    }
        //}


        public Bitmap BitmapFromImageSource(ImageSource imageSource)
        {
            var bitmapSource = imageSource as BitmapSource;
            if (bitmapSource == null)
                return null;

            if (bitmapSource.CanFreeze && !bitmapSource.IsFrozen)
                bitmapSource.Freeze(); // optional, makes it thread-safe

            using (var outStream = new MemoryStream())
            {
                BitmapEncoder encoder = new BmpBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmapSource));
                encoder.Save(outStream);
                outStream.Seek(0, SeekOrigin.Begin);
                return new Bitmap(outStream);
            }
        }



        public Bitmap BFISForPreDetect(ImageSource imageSource)
        {
            var bitmapSource = imageSource as BitmapSource;
            if (bitmapSource == null)
                return null;

            double scaleX = bitmapSource.DpiX / 1; // 96 convert dpi
            double scaleY = bitmapSource.DpiY / 4;

            int scaledWidth = (int)(bitmapSource.PixelWidth * scaleX);
            int scaledHeight = (int)(bitmapSource.PixelHeight * scaleY);

            using (MemoryStream outStream = new MemoryStream())
            {
                BitmapEncoder encoder = new BmpBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmapSource));
                encoder.Save(outStream);

                using (var tempBmp = new Bitmap(outStream))
                {
                    Bitmap scaledBmp = new Bitmap(tempBmp, new System.Drawing.Size(scaledWidth, scaledHeight));
                    return new Bitmap(scaledBmp);
                }
            }
        }



        private void SaveBitmap()
        {
            ConvertFrameToEmguImage(_lastFrame);

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "PNG Image|*.png|JPEG Image|*.jpg|Bitmap Image|*.bmp",
                Title = "Save processed image",
                FileName = "result.png"
            };

            if (dialog.ShowDialog() == true)
            {
                image.Save(dialog.FileName);
                MessageBox.Show("Image saved successfully!");
            }

        }
        private static System.Windows.Media.PixelFormat GetWindowsPixelFormat(uint bitsPerPixel)
        {
            if (bitsPerPixel == 8) return PixelFormats.Gray8;
            if (bitsPerPixel == 16) return PixelFormats.Gray16;
            throw new Exception("Only 8 and 16 bit data supported.");
        }
        private void ButtonBitmap_Click(object sender, RoutedEventArgs e)
        {
            SaveBitmap();
        }
        private static void SetupParameters(ICamera camera)
        {
            // Load the factory default user set
            camera.OpenUserSet(UserSetId.DEFAULT).Load();

            // Set parameters programatically in register streaming to make all
            // changes in one atomic operation.
            camera.WithRegisterStreaming(parameters =>
            {
                parameters.DeviceScanType.Set(DeviceScanType.LINESCAN_3D);
                var sensorRegion = parameters.Region(RegionId.REGION_1);
                // Adjust your exposure time as needed
                sensorRegion.ExposureTime.Set(20);

                var extractionRegion =
                    parameters.Region(RegionId.SCAN_3D_EXTRACTION_1);
                var rangeComponent =
                    extractionRegion.Component(ComponentId.RANGE);
                rangeComponent.PixelFormat.Set(
                    Sick.GenIStream.PixelFormat.COORD_3D_C16);
            });
        }
        private void ButtonPng_Click(object sender, RoutedEventArgs e)
        {
            if (SensorImage.Source is BitmapSource bitmapSource)
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "PNG Files (*.png)|*.png",
                    DefaultExt = ".png",
                    FileName = "image.png"
                };

                if (dialog.ShowDialog() == true)
                {
                    SaveBitmapSourceAsPng(bitmapSource, dialog.FileName);
                }
            }
            else
            {
                MessageBox.Show("No image to save.");
            }
        }
        private void SaveBitmapSourceAsPng(BitmapSource bitmapSource, string filePath)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmapSource));

            using (var fileStream = new FileStream(filePath, FileMode.Create))
            {
                encoder.Save(fileStream);
            }

            MessageBox.Show($"Image saved to: {filePath}");
        }

        private void ButtonLoadImg_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "iCon frame files (*.dat;*.xml)|*.dat;*.xml",
                Title = "Load a saved iCon frame"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    // Get file path without extension
                    string filePathWithoutExt = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(dialog.FileName),
                        System.IO.Path.GetFileNameWithoutExtension(dialog.FileName)
                    );

                    // Load frame
                    IFrame loadedFrame = IFrame.Load(filePathWithoutExt, IFrame.LoadMode.LOAD_FLOAT_AS_UNSIGNED);

                    _lastFrame = loadedFrame;
                    myMode = 1;
                    OutlinedComboBox.SelectedIndex = 0;
                    DispatchFrame(loadedFrame);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to load frame: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
        [DllImport("kernel32.dll")]
        private static extern bool WriteFile(IntPtr hFile, IntPtr lpBuffer, int NumberOfBytesToWrite, out int lpNumberOfBytesWritten, IntPtr lpOverlapped);


        public string SaveRangeAsBCRF(string filePath)
        {
            const int headerSize = 2048;
            int width = (int)_range.GetWidth();
            int height = (int)_range.GetDeliveredHeight();
            int voidPixels = 0;

            float[] signalZ = new float[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var point = _range.GetPoint((ushort)x, (ushort)y);
                    float z = float.NaN;

                    if (!float.IsNaN((float)point.Z))
                        z = (float)(point.Z / 1000.0); // convert μm to mm
                    else
                        voidPixels++;

                    signalZ[y * width + x] = z;
                }
            }

            // Build header
            string header = string.Format(
        @"fileformat = {0}
headersize = {1}
xpixels = {2}
ypixels = {3}
xlength = {4}
ylength = {5}
scanspeed = -1000
xunit = mm
yunit = mm
zunit = mm
intelmode = 1
bit2nm = 1
xoffset = 0
yoffset = 0
voidpixels = {6}
zmin = 0
forcecurve = 0
",
            "bcrf", headerSize, width, height,
            4096, // xlength 
            2500, // ylength
            voidPixels
            );

            using (var fs = new FileStream(filePath, FileMode.Create))
            {
                var bytes = System.Text.Encoding.ASCII.GetBytes(header);
                var pad = Enumerable.Repeat((byte)'%', headerSize - bytes.Length).ToArray();
                fs.Write(bytes, 0, bytes.Length);
                fs.Write(pad, 0, pad.Length);

                unsafe
                {
                    var hFile = fs.SafeFileHandle.DangerousGetHandle();
                    fixed (float* p = signalZ)
                    {
                        WriteFile(hFile, (IntPtr)p, signalZ.Length * sizeof(float), out int written, IntPtr.Zero);
                        Console.WriteLine($"Total bytes written: {written}");
                    }
                }
            }

            return filePath;
        }



        private void trkThresholds_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SensorImage.Source == null) return;
            Button_Click(this, new RoutedEventArgs());
            //PreDetect();
        }

        //private async void ButtonCsv_Click(object sender, RoutedEventArgs e)
        //{
        //    if (_range == null)
        //    {
        //        MessageBox.Show("No range data available.");
        //        return;
        //    }

        //    var dialog = new Microsoft.Win32.SaveFileDialog
        //    {
        //        Filter = "CSV File|*.csv",
        //        FileName = "range_data.csv"
        //    };

        //    if (dialog.ShowDialog() != true)
        //        return;

        //    string fileName = dialog.FileName;

        //    try
        //    {
        //        await Task.Run(() =>
        //        {
        //            int width = (int)_range.GetWidth();
        //            int height = (int)_range.GetDeliveredHeight();

        //            using (var writer = new StreamWriter(fileName))
        //            {
        //                writer.WriteLine("x,y,z"); // CSV header

        //                for (int y = 0; y < height; y++)
        //                {
        //                    for (int x = 0; x < width; x++)
        //                    {
        //                        var point = _range.GetPoint((ushort)x, (ushort)y);
        //                        if (!double.IsNaN(point.Z))
        //                        {
        //                            writer.WriteLine($"{point.X:F3},{point.Y:F3},{point.Z:F3}");
        //                        }
        //                    }
        //                }
        //            }
        //        });

        //        MessageBox.Show("CSV export complete!");
        //    }
        //    catch (Exception ex)
        //    {
        //        MessageBox.Show($"Failed to export CSV: {ex.Message}");
        //    }
        //}

        private async void ButtonCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_range == null)
            {
                MessageBox.Show("No range data available.");
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV File|*.csv",
                FileName = "raw_data.csv"
            };

            if (dialog.ShowDialog() != true)
                return;

            string fileName = dialog.FileName;

            try
            {
                await Task.Run(() =>
                {
                    int width = (int)_range.GetWidth();
                    int height = (int)_range.GetDeliveredHeight();

                    using (var writer = new StreamWriter(fileName))
                    {
                        for (int y = 0; y < height; y++) // each row
                        {
                            List<string> row = new List<string>();

                            for (int x = 0; x < width; x++) // each column
                            {
                                var p = _range.GetPoint((ushort)x, (ushort)y);
                                if (!double.IsNaN(p.Z) && p.Z > 0)
                                    row.Add(p.Z.ToString("F3"));
                                else
                                    row.Add("0");
                            }

                            writer.WriteLine(string.Join(",", row));
                        }
                    }
                });

                MessageBox.Show("CSV export completed!");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to export CSV: {ex.Message}");
            }
        }




        int myMode;
        private void OutlinedComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string selected = (OutlinedComboBox.SelectedItem as ComboBoxItem)?.Content as string;

            if (selected == "Range")
            {
                myMode = 1;
            }
            else if (selected == "Reflectance")
            {
                myMode = 2;
            }

            if (_lastFrame != null)
            {
                DispatchFrame(_lastFrame);
            }
        }
        private void ConvertFrameToEmguImage(IFrame frame)
        {
            IComponent component;

            if (myMode == 1)
                component = frame.GetRange().CopyUnpacked();
            else if (myMode == 2)
                component = frame.GetReflectance().CopyUnpacked();
            else
                throw new Exception("Invalid mode");

            int width = (int)component.GetWidth();
            int height = (int)component.GetDeliveredHeight();
            uint bpp = component.GetBitsPerPixel();
            int stride = (int)component.GetStride();

            // Hạn chế: chỉ xử lý 8-bit và 16-bit như GetWindowsPixelFormat yêu cầu
            System.Windows.Media.PixelFormat pixelFormat;
            if (bpp == 8)
                pixelFormat = PixelFormats.Gray8;
            else if (bpp == 16)
                pixelFormat = PixelFormats.Gray16;
            else
                throw new Exception("Unsupported bit depth. Only 8 and 16-bit supported.");

            // 1. Tạo BitmapSource từ raw data (giống SaveBitmap)
            BitmapSource bitmapSource = BitmapSource.Create(
                width, height,
                96, 96,
                pixelFormat,
                null,
                component.GetData(),
                (int)component.GetDeliveredDataSize(),
                stride
            );

            // 2. Convert BitmapSource -> System.Drawing.Bitmap
            var encoder = new BmpBitmapEncoder(); // dùng Bmp để tránh nén JPEG
            encoder.Frames.Add(BitmapFrame.Create(bitmapSource));
            Bitmap bmp;
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                bmp = new Bitmap(stream);
            }

            // 3. Convert Bitmap -> EmguCV Image<Bgr, byte>
            image = BitmapExtension.ToImage<Bgr, byte>(bmp);
        }


        private void ButtonBcrf_Click(object sender, RoutedEventArgs e)
        {
            if (_range == null)
            {
                MessageBox.Show("No range data available.");
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "BCRF Files|*.bcrf",
                FileName = "range_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bcrf"
            };

            if (dialog.ShowDialog() == true)
            {
                SaveRangeAsBCRF(dialog.FileName);
                MessageBox.Show("BCRF file saved.");
            }
        }
        private void NumericTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox tb)
            {
                //if (double.TryParse(tb.Text, out double value))
                //{
                //    double min = 0, max = 10000;

                //    if (tb == txtMinContourArea) { min = 100; max = 50000; }
                //    else if (tb == txtAngleTorence) { min = 0; max = 90; }
                //    else if (tb == txtMinAspectRatio) { min = 0.1; max = 10; }
                //    else if (tb == txtMaxAspectRatio) { min = 0.1; max = 10; }

                //    value = Math.Max(min, Math.Min(max, value));
                //    tb.Text = value.ToString();

                //    if (SensorImage.Source == null) return;
                //    Button_Click(this, new RoutedEventArgs());
                //}


            }
        }

        // Utility function to show intermediate result
        private void ShowImage(Bitmap bmp, string title)
        {
            string filename = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{title}.png");
            bmp.Save(filename);
            System.Diagnostics.Process.Start("explorer", filename); // Open in default viewer
        }

        private void ButtonConvert_Click(object sender, RoutedEventArgs e)
        {
            var bmp = BitmapFromImageSource(DetectImage.Source);
            image = BitmapExtension.ToImage<Bgr, byte>(bmp);
            if (image == null) return;

            try
            {
                var gray = image.Convert<Gray, byte>();
                var blurred = gray.SmoothGaussian(5);
                double thresholdValue = trkThresholds.Value;

                Mat binary = new Mat();
                CvInvoke.Threshold(blurred, binary, thresholdValue, 255, ThresholdType.Binary);

                using (Bitmap binaryBitmap = binary.ToImage<Gray, byte>().ToBitmap())
                {
                    IntPtr hBitmap = binaryBitmap.GetHbitmap();
                    DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    DeleteObject(hBitmap); // Clean up
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error showing binary image: {ex.Message}");
            }
        }

        private void ButtonSavePositions_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV file (*.csv)|*.csv",
                FileName = "z_values.csv"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    string csvLine = string.Join(",", _lastZValues.Select(z => z.ToString("F3")));
                    File.WriteAllText(dialog.FileName, csvLine);
                    MessageBox.Show("CSV saved successfully!", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to save CSV: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void ButtonDat_Click(object sender, RoutedEventArgs e)
        {
            if (_lastFrame == null)
            {
                MessageBox.Show("No frame available to save.");
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "iCon files (*.dat)|*.dat",
                FileName = "frame_output.dat"
            };


            if (dialog.ShowDialog() == true)
            {
                string filePathWithoutExt = System.IO.Path.Combine(
                       System.IO.Path.GetDirectoryName(dialog.FileName),
                       System.IO.Path.GetFileNameWithoutExtension(dialog.FileName));

                try
                {

                    _lastFrame.Save(filePathWithoutExt, IFrame.SaveCalibratedMode.RANGE_AS_UNSIGNED);

                    MessageBox.Show("Frame saved successfully!");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to save frame: " + ex.Message);
                }
            }

        }

        private void ButtonLoadFrame_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "iCon frame files (*.dat;*.xml)|*.dat;*.xml",
                Title = "Load a saved iCon frame"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    // Get file path without extension
                    string filePathWithoutExt = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(dialog.FileName),
                        System.IO.Path.GetFileNameWithoutExtension(dialog.FileName)
                    );

                    // Load frame
                    IFrame loadedFrame = IFrame.Load(filePathWithoutExt, IFrame.LoadMode.LOAD_FLOAT_AS_UNSIGNED);

                    _lastFrame = loadedFrame;
                    myMode = 1;
                    OutlinedComboBox.SelectedIndex = 0;
                    DispatchFrame(loadedFrame);

                    MessageBox.Show("Frame loaded successfully!");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to load frame: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void Label_MouseMove(object sender, MouseEventArgs e)
        {

        }

        private void txtZMin_KeyDown(object sender, KeyEventArgs e)
        {

        }

        private void txtZMax_KeyDown(object sender, KeyEventArgs e)
        {

        }

        private void ButtonComZ_Click(object sender, RoutedEventArgs e)
        {
            if (image == null || bestContour == null)
            {
                return;
            }

            try
            {
                var (resultImage, zValues) = DrawAllCircleAndComputeZ(bestContour);
                UpdateZTextBoxes(zValues);

                DetectImage.Source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                   resultImage.ToBitmap().GetHbitmap(),
                   IntPtr.Zero,
                   Int32Rect.Empty,
                   BitmapSizeOptions.FromEmptyOptions()
               );
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}");
            }
        }
        private void ButtonCopy_Click(object sender, RoutedEventArgs e)
        {
            if (_lastZValues == null || _lastZValues.Length == 0)
            {
                return;
            }


            string zText = string.Join("\t", _lastZValues.Select(z => z.ToString()));

            Clipboard.SetText(zText);
            ZSnackbar.MessageQueue?.Enqueue("Copyed Z values to clipboard!");

        }
        #region extract line logic 

        private Line _drawnLine;
        private bool _isDrawingLineMode = false;   // toggled by button
        private bool _isDraggingLine = false;      // true only while dragging
        private System.Windows.Point _startPoint;
        private System.Windows.Point _endPoint;

        private void ButtonDrawLineMode_Click(object sender, RoutedEventArgs e)
        {
            _isDrawingLineMode = !_isDrawingLineMode;

            if (_isDrawingLineMode)
            {
                ButtonDrawLineMode.Style = (Style)FindResource("MaterialDesignRaisedButton"); // filled background
                OverlayCanvas.IsHitTestVisible = false;
            }
            else
            {
                ButtonDrawLineMode.Style = (Style)FindResource("MaterialDesignOutlinedButton"); // outlined style

            }
        }

        private void DetectImage_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_isDrawingLineMode)
            {
                _startPoint = e.GetPosition(DetectImage);
                _isDraggingLine = true;

                OverlayCanvas.Children.Clear();
                _drawnLine = null;

                _drawnLine = new Line
                {
                    Stroke = System.Windows.Media.Brushes.Red,
                    StrokeThickness = 2,
                    X1 = _startPoint.X,
                    Y1 = _startPoint.Y,
                    X2 = _startPoint.X,
                    Y2 = _startPoint.Y
                };

                OverlayCanvas.Children.Add(_drawnLine);
                Mouse.Capture(DetectImage);
            }

        }

        private void DetectImage_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDrawingLineMode && _drawnLine != null && _isDraggingLine)
            {
                _endPoint = e.GetPosition(DetectImage);
                Mouse.Capture(null);
                _isDraggingLine = false;
                ExtractZAlongLineAndDraw(_startPoint, _endPoint);
            }
        }


        private void ExtractZAlongLineAndDraw(System.Windows.Point start, System.Windows.Point end)
        {
            if (_range == null) return;

            int steps = (int)Math.Sqrt(Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2));
            var zList = new List<double>();
            var xList = new List<int>();

            for (int i = 0; i <= steps; i++)
            {
                double t = (double)i / steps;
                double px = start.X + t * (end.X - start.X);
                double py = start.Y + t * (end.Y - start.Y);

                // Convert to _range coordinate space
                int dataX = (int)(px * _range.GetWidth() / DetectImage.ActualWidth);
                int dataY = (int)(py * _range.GetDeliveredHeight() / DetectImage.ActualHeight);

                if (dataX >= 0 && dataX < _range.GetWidth() &&
                    dataY >= 0 && dataY < _range.GetDeliveredHeight())
                {
                    var point = _range.GetPoint((ushort)dataX, (ushort)dataY);
                    if (!double.IsNaN(point.Z))
                    {
                        zList.Add(point.Z);
                        xList.Add(i);
                    }
                }
            }

            ShowZChartInline(xList.ToArray(), zList.ToArray());
            _lastZValuesForMedian = zList.ToArray();
        }
        private void ShowZChartInline(int[] x, double[] z)
        {
            ZChart.Series.Clear();

            ZChart.Series.Add(new LineSeries
            {
                Title = "Z Profile",
                Values = new ChartValues<double>(z),
                PointGeometrySize = 5,
                StrokeThickness = 2
            });

            ZChart.Visibility = Visibility.Visible;
        }

        private void ButtonRefresh_Click(object sender, RoutedEventArgs e)
        {
            OverlayCanvas.Children.Clear();
            if (_draggableSquare == null) return;
            OverlayCanvas.IsHitTestVisible = false;
            OverlayCanvas.Children.Remove(_draggableSquare);
            _draggableSquare = null;
        }
        #endregion

        #region measurements area

        private System.Windows.Shapes.Rectangle _draggableSquare;
        private bool _isDraggingSquare = false;
        private bool _isResizingSquare = false;
        private System.Windows.Point _lastMousePosition;
        private const double ResizeEdgeThreshold = 10;

        private void InitializeSquare()
        {
            _draggableSquare = new System.Windows.Shapes.Rectangle
            {
                Width = 100,
                Height = 100,
                Stroke = Brushes.Yellow,
                StrokeThickness = 2,
                Fill = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            OverlayCanvas.Children.Add(_draggableSquare);


            Canvas.SetLeft(_draggableSquare, (OverlayCanvas.ActualWidth - _draggableSquare.Width) / 2);
            Canvas.SetTop(_draggableSquare, (OverlayCanvas.ActualHeight - _draggableSquare.Height) / 2);
        }

        private enum MousePosition
        {
            None,
            Inside,
            NearEdge
        }

        private MousePosition GetMousePositionOnSquare(System.Windows.Point mousePos)
        {
            if (_draggableSquare == null)
                return MousePosition.None;

            double left = Canvas.GetLeft(_draggableSquare);
            double top = Canvas.GetTop(_draggableSquare);
            double right = left + _draggableSquare.Width;
            double bottom = top + _draggableSquare.Height;

            var rect = new Rect(left, top, _draggableSquare.Width, _draggableSquare.Height);

            if (!rect.Contains(mousePos))
                return MousePosition.None;

            // Nếu hình vuông quá nhỏ → chỉ cho phép kéo, không resize
            const double minSizeForResize = 40;
            if (_draggableSquare.Width < minSizeForResize || _draggableSquare.Height < minSizeForResize)
                return MousePosition.Inside;

            // Nếu đủ lớn thì xét logic resize
            if (Math.Abs(mousePos.X - left) < ResizeEdgeThreshold ||
                Math.Abs(mousePos.X - right) < ResizeEdgeThreshold ||
                Math.Abs(mousePos.Y - top) < ResizeEdgeThreshold ||
                Math.Abs(mousePos.Y - bottom) < ResizeEdgeThreshold)
            {
                return MousePosition.NearEdge;
            }

            return MousePosition.Inside;
        }


        private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _lastMousePosition = e.GetPosition(OverlayCanvas);

            switch (GetMousePositionOnSquare(_lastMousePosition))
            {
                case MousePosition.Inside:
                    _isDraggingSquare = true;
                    break;
                case MousePosition.NearEdge:
                    _isResizingSquare = true;
                    break;
                default:
                    return;
            }

            OverlayCanvas.CaptureMouse();
        }

        private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _isDraggingSquare = false;
            _isResizingSquare = false;
            OverlayCanvas.ReleaseMouseCapture();
        }

        private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (_draggableSquare == null)
                return;

            var currentPos = e.GetPosition(OverlayCanvas);
            double dx = currentPos.X - _lastMousePosition.X;
            double dy = currentPos.Y - _lastMousePosition.Y;

            if (_isDraggingSquare)
            {
                double newLeft = Canvas.GetLeft(_draggableSquare) + dx;
                double newTop = Canvas.GetTop(_draggableSquare) + dy;

                Canvas.SetLeft(_draggableSquare, newLeft);
                Canvas.SetTop(_draggableSquare, newTop);

                UpdateZFromRect();
            }
            else if (_isResizingSquare)
            {
                double newWidth = _draggableSquare.Width + dx;
                double newHeight = _draggableSquare.Height + dy;

                if (newWidth >= 10 && newHeight >= 10)
                {
                    _draggableSquare.Width = newWidth;
                    _draggableSquare.Height = newHeight;

                    UpdateZFromRect();
                }
            }

            else
            {
                switch (GetMousePositionOnSquare(currentPos))
                {
                    case MousePosition.Inside:
                        _draggableSquare.Cursor = Cursors.SizeAll;
                        break;
                    case MousePosition.NearEdge:
                        _draggableSquare.Cursor = Cursors.SizeNWSE;
                        break;
                    default:
                        _draggableSquare.Cursor = Cursors.Arrow;
                        break;
                }
            }

            _lastMousePosition = currentPos;
        }
        private void UpdateZFromRect()
        {
            double left = Canvas.GetLeft(_draggableSquare);
            double top = Canvas.GetTop(_draggableSquare);
            double width = _draggableSquare.Width;
            double height = _draggableSquare.Height;

            var rect = new Rect(left, top, width, height);


            ComputeZInRect(rect);
        }
        private void ComputeZInRect(Rect rect)
        {
            if (_range == null) return;

            int startX = (int)(rect.Left * _range.GetWidth() / DetectImage.ActualWidth);
            int startY = (int)(rect.Top * _range.GetDeliveredHeight() / DetectImage.ActualHeight);
            int endX = (int)(rect.Right * _range.GetWidth() / DetectImage.ActualWidth);
            int endY = (int)(rect.Bottom * _range.GetDeliveredHeight() / DetectImage.ActualHeight);

            var zList = new List<double>();
            bool hasNaN = false;

            for (int y = startY; y < endY; y++)
            {
                for (int x = startX; x < endX; x++)
                {
                    var p = _range.GetPoint((ushort)x, (ushort)y);
                    if (double.IsNaN(p.Z))
                    {
                        hasNaN = true;
                    }
                    else
                    {
                        zList.Add(p.Z);
                    }
                }
            }

            if (zList.Count > 0)
            {
                double avg = zList.Average();
                double max = zList.Max();

                txtavgZArea.Text = avg.ToString("F3");
                txtMaxZArea.Text = max.ToString("F3");
                txtMinZArea.Text = hasNaN ? "missing data" : zList.Min().ToString("F3");
            }
            else
            {
                txtavgZArea.Text = "missing data";
                txtMaxZArea.Text = "missing data";
                txtMinZArea.Text = "missing data";
            }
        }


        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            InitializeSquare();
        }

        private void ButtonAddArea_Click(object sender, RoutedEventArgs e)
        {
            if (_draggableSquare != null) return;
            OverlayCanvas.IsHitTestVisible = true;
            double centerX = DetectImage.ActualWidth / 2;
            double centerY = DetectImage.ActualHeight / 2;

            _draggableSquare = new System.Windows.Shapes.Rectangle
            {
                Width = 69,
                Height = 69,
                Stroke = System.Windows.Media.Brushes.Red,
                StrokeThickness = 2,
                Fill = System.Windows.Media.Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            OverlayCanvas.Children.Add(_draggableSquare);

            Canvas.SetLeft(_draggableSquare, centerX - _draggableSquare.Width / 2);
            Canvas.SetTop(_draggableSquare, centerY - _draggableSquare.Height / 2);
        }

        private void ButtonRemoveArea_Click(object sender, RoutedEventArgs e)
        {
            if (_draggableSquare == null) return;
            OverlayCanvas.IsHitTestVisible = false;
            OverlayCanvas.Children.Remove(_draggableSquare);
            _draggableSquare = null;
        }




        #endregion
    }

    // Converter used to enable/disable Connect button depending on camera
    // connection state
    [ValueConversion(typeof(bool), typeof(bool))]
    public class InverseBooleanConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter,
            System.Globalization.CultureInfo culture)
        {
            if (targetType != typeof(bool))
                throw new InvalidOperationException(
                    "The target must be a boolean");

            return !(bool)value;
        }

        public object ConvertBack(object value, Type targetType,
            object parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
