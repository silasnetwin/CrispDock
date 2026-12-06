import math, os, struct
from PIL import Image, ImageDraw

root = r"C:\Users\silas\Documents\dev\CrispDock"
assets = os.path.join(root, "assets", "icon")
os.makedirs(assets, exist_ok=True)

def lerp(a,b,t): return a + (b-a)*t

def draw_icon(size):
    s = size
    img = Image.new('RGBA', (s, s), (0,0,0,0))
    d = ImageDraw.Draw(img)

    # Background rounded rect
    pad = max(1, s // 16)
    r = max(2, s // 5)
    # gradient-like by drawing layers
    bg_top = (18, 34, 52, 255)
    bg_bot = (10, 20, 34, 255)
    # draw rounded rect background
    # simple vertical gradient fill
    for y in range(pad, s-pad):
        t = (y-pad) / max(1, (s-pad*2-1))
        col = tuple(int(lerp(bg_top[i], bg_bot[i], t)) for i in range(4))
        d.line([(pad, y), (s-pad-1, y)], fill=col)
    # mask to rounded rect
    mask = Image.new('L', (s,s), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([pad, pad, s-pad-1, s-pad-1], radius=r, fill=255)
    img.putalpha(mask)

    d = ImageDraw.Draw(img)

    # subtle border
    border_col = (60, 110, 140, 90)
    d.rounded_rectangle([pad, pad, s-pad-1, s-pad-1], radius=r, outline=border_col, width=max(1, s//64))

    cx = s/2
    # Shelf / dock shape (a tray)
    tray_w = s * 0.56
    tray_h = s * 0.18
    tray_left = cx - tray_w/2
    tray_right = cx + tray_w/2
    tray_top = s * 0.58
    tray_bottom = tray_top + tray_h
    stroke = max(2, s // 14)
    cyan = (61, 214, 208, 255)
    cyan2 = (80, 190, 235, 255)

    # Draw tray as U shape: bottom + sides
    # bottom bar
    d.rounded_rectangle([tray_left, tray_bottom - stroke, tray_right, tray_bottom], radius=max(1, stroke//2), fill=cyan)
    # left side
    d.rounded_rectangle([tray_left, tray_top, tray_left + stroke, tray_bottom], radius=max(1, stroke//2), fill=cyan)
    # right side
    d.rounded_rectangle([tray_right - stroke, tray_top, tray_right, tray_bottom], radius=max(1, stroke//2), fill=cyan)

    # Arrow pointing down into tray
    arrow_top = s * 0.24
    arrow_bottom = s * 0.54
    arrow_w = s * 0.16
    shaft_w = max(2, s // 10)
    head_w = max(4, s // 5.2)
    head_h = max(3, s // 6.5)

    # shaft
    d.rectangle([cx - shaft_w/2, arrow_top, cx + shaft_w/2, arrow_bottom - head_h*0.45], fill=cyan2)
    # head triangle
    head_top_y = arrow_bottom - head_h
    points = [
        (cx - head_w/2, head_top_y),
        (cx + head_w/2, head_top_y),
        (cx, arrow_bottom)
    ]
    d.polygon(points, fill=cyan2)

    # small sparkle/highlight dot to give modern feel (optional, only for larger sizes)
    if s >= 48:
        dot_r = max(1, s // 22)
        dot_x = tray_right - s*0.06
        dot_y = s * 0.30
        d.ellipse([dot_x-dot_r, dot_y-dot_r, dot_x+dot_r, dot_y+dot_r], fill=(120, 255, 245, 180))

    return img

# Save PNGs
sizes = [16, 24, 32, 48, 64, 128, 256]
images = {}
for sz in sizes:
    img = draw_icon(sz)
    images[sz] = img
    img.save(os.path.join(assets, f"icon-{sz}.png"))

# Also save 256 as main png
images[256].save(os.path.join(root, "assets", "icon", "CrispDock.png"))

# Build ICO with multiple sizes
ico_sizes = [16, 24, 32, 48, 64, 128, 256]
ico_images = [images[sz] for sz in ico_sizes]
# Pillow can save ico with sizes
ico_path = os.path.join(root, "app.ico")
# Save using Pillow ICO support
base = images[256].copy()
base.save(ico_path, format='ICO', sizes=[(sz, sz) for sz in ico_sizes], append_images=[images[sz].copy() for sz in ico_sizes if sz != 256])

print('ico saved', os.path.getsize(ico_path))
