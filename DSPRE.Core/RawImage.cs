namespace DSPRE
{
    /// <summary>
    /// A UI-toolkit-agnostic bitmap: raw 32-bit pixels in <b>BGRA</b> byte order (Avalonia's <c>Bgra8888</c>),
    /// straight (un-premultiplied) alpha, top-down rows, tightly packed (stride = Width*4).
    /// </summary>
    public sealed class RawImage
    {
        public int Width { get; }
        public int Height { get; }

        /// <summary>BGRA8888, straight alpha, top-down, length = Width*Height*4.</summary>
        public byte[] Bgra { get; }

        public RawImage(int width, int height, byte[] bgra)
        {
            Width = width;
            Height = height;
            Bgra = bgra;
        }

        public RawImage(int width, int height)
            : this(width, height, new byte[checked(width * height * 4)])
        {
        }

        public bool IsEmpty => Width <= 0 || Height <= 0 || Bgra == null || Bgra.Length == 0;

        public int Stride => Width * 4;

        public byte[] ToRgba()
        {
            byte[] rgba = new byte[Width * Height * 4];
            for (int i = 0; i < Width * Height && i * 4 + 3 < Bgra.Length; i++)
                (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (Bgra[i * 4 + 2], Bgra[i * 4 + 1], Bgra[i * 4], Bgra[i * 4 + 3]);
            return rgba;
        }

        /// <summary>Sets one pixel (bounds-unchecked). Channels are 0-255, straight alpha.</summary>
        public void SetPixel(int x, int y, byte r, byte g, byte b, byte a)
        {
            int i = (y * Width + x) * 4;
            Bgra[i] = b;
            Bgra[i + 1] = g;
            Bgra[i + 2] = r;
            Bgra[i + 3] = a;
        }
    }
}
