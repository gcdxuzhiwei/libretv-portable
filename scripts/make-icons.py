from pathlib import Path

from PIL import Image, ImageDraw


output = Path(__file__).resolve().parents[1] / '.build'
output.mkdir(parents=True, exist_ok=True)


for name, color in [('running', '#087664'), ('idle', '#596777')]:
    icon = Image.new('RGBA', (256, 256))
    canvas = ImageDraw.Draw(icon)
    canvas.rounded_rectangle((12, 12, 243, 243), radius=50, fill=color)
    canvas.rounded_rectangle((49, 62, 207, 175), radius=16, outline='#FFFFFF', width=11)
    canvas.polygon([(107, 89), (107, 149), (157, 119)], fill='#FFFFFF')
    canvas.rounded_rectangle((93, 186, 163, 196), radius=5, fill='#FFFFFF')
    icon.save(output / f'LibreTV-{name}.ico', sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (48, 48), (64, 64), (256, 256)], bitmap_format='bmp')
