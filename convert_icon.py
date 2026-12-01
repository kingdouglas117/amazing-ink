from PIL import Image
import sys

if len(sys.argv) < 3:
    print("Usage: convert_icon.py <input.png> <output.ico>")
    sys.exit(1)

input_path = sys.argv[1]
output_path = sys.argv[2]

try:
    img = Image.open(input_path)
    # Ensure it's square
    w, h = img.size
    if w != h:
        size = max(w, h)
        new_img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        new_img.paste(img, ((size - w) // 2, (size - h) // 2))
        img = new_img
        
    icon_sizes = [(16,16), (32,32), (48,48), (64,64), (128,128), (256,256)]
    img.save(output_path, format='ICO', sizes=icon_sizes)
    print(f"Successfully converted to {output_path}")
except Exception as e:
    print(f"Error: {e}")
