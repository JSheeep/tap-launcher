"""Draws the app icon: a key cap with a search bar on it."""
from PIL import Image, ImageDraw
S = 1024
im = Image.new('RGBA', (S, S)); d = ImageDraw.Draw(im)
d.rounded_rectangle((48, 48, 976, 976), 220, fill='#1b1b1c')
d.rounded_rectangle((208, 392, 816, 536), 56, fill='#ededee')
d.rounded_rectangle((208, 600, 600, 664), 32, fill='#6d6e72')
d.rounded_rectangle((264, 432, 284, 496), 10, fill='#1b1b1c')
im.save('assets/tap.png')
im.resize((256, 256), Image.LANCZOS).save('assets/tap.ico', sizes=[(n, n) for n in (16, 20, 24, 32, 40, 48, 64, 128, 256)])

# The picture beside the installer's last page.
side = Image.new('RGB', (164, 314), '#1b1b1c')
bar = ImageDraw.Draw(side)
bar.rounded_rectangle((26, 132, 138, 158), 8, fill='#ededee')
bar.rounded_rectangle((26, 170, 98, 180), 5, fill='#6d6e72')
bar.rounded_rectangle((26, 190, 82, 200), 5, fill='#47484b')
bar.rectangle((36, 139, 38, 151), fill='#1b1b1c')
side.save('installer/side.bmp')
