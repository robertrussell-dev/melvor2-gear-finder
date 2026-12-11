"""Draws the Gear Finder Nexus header (1300x372): title on the left, a mock of the Not owned section on the right."""
import sys
from PIL import Image, ImageDraw, ImageFont

W, H = 1300, 372
OUT = sys.argv[1]

BG = (20, 23, 30)
PANEL = (34, 39, 49)
CARD = (44, 50, 62)
CARD_SEL = (56, 64, 80)
EDGE = (70, 80, 98)
TEXT = (230, 232, 236)
DIM = (140, 147, 160)
GOLD = (226, 178, 64)
GREEN = (74, 160, 92)
RED = (214, 86, 80)

F = "C:/Windows/Fonts/"
def font(name, size): return ImageFont.truetype(F + name, size)

title = font("bahnschrift.ttf", 84)
tag = font("segoeui.ttf", 24)
small = font("segoeui.ttf", 17)
smallb = font("segoeuib.ttf", 17)
label = font("segoeuib.ttf", 15)
tiny = font("segoeui.ttf", 14)

img = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(img)

# Faint square grid in the background, like slots.
for x in range(0, W, 31):
    d.line([(x, 0), (x, H)], fill=(25, 29, 37))
for y in range(0, H, 31):
    d.line([(0, y), (W, y)], fill=(25, 29, 37))

# Left: title block.
d.rectangle([48, 96, 54, 276], fill=GOLD)
d.text((76, 88), "GEAR FINDER", font=title, fill=TEXT)
d.text((80, 190), "See every item you don't own yet,", font=tag, fill=DIM)
d.text((80, 222), "where it comes from, and go get it.", font=tag, fill=DIM)
d.text((80, 270), "MELVOR IDLE 2  /  MELVOR MOD LOADER", font=label, fill=GOLD)


# Simple square icons drawn with polygons.
def icon(kind, x, y, s, col):
    c = col
    if kind == "sword":
        d.polygon([(x + s * .78, y + s * .12), (x + s * .88, y + s * .22), (x + s * .42, y + s * .68), (x + s * .32, y + s * .58)], fill=c)
        d.rectangle([x + s * .22, y + s * .66, x + s * .40, y + s * .72], fill=c)
        d.line([(x + s * .26, y + s * .60), (x + s * .40, y + s * .74)], fill=c, width=4)
        d.line([(x + s * .30, y + s * .70), (x + s * .16, y + s * .84)], fill=c, width=5)
    elif kind == "shield":
        d.polygon([(x + s * .2, y + s * .16), (x + s * .8, y + s * .16), (x + s * .8, y + s * .5), (x + s * .5, y + s * .86), (x + s * .2, y + s * .5)], fill=c)
        d.line([(x + s * .5, y + s * .22), (x + s * .5, y + s * .74)], fill=BG, width=3)
    elif kind == "helm":
        d.rectangle([x + s * .24, y + s * .2, x + s * .76, y + s * .78], fill=c)
        d.rectangle([x + s * .34, y + s * .44, x + s * .66, y + s * .52], fill=BG)
        d.rectangle([x + s * .47, y + s * .52, x + s * .53, y + s * .78], fill=BG)
    elif kind == "pick":
        d.polygon([(x + s * .14, y + s * .34), (x + s * .5, y + s * .14), (x + s * .86, y + s * .34), (x + s * .5, y + s * .24)], fill=c)
        d.line([(x + s * .5, y + s * .22), (x + s * .5, y + s * .88)], fill=c, width=5)
    elif kind == "ring":
        d.ellipse([x + s * .24, y + s * .3, x + s * .76, y + s * .82], outline=c, width=5)
        d.rectangle([x + s * .42, y + s * .16, x + s * .58, y + s * .3], fill=c)
    elif kind == "boots":
        d.polygon([(x + s * .28, y + s * .14), (x + s * .54, y + s * .14), (x + s * .54, y + s * .56),
                   (x + s * .78, y + s * .64), (x + s * .84, y + s * .76), (x + s * .84, y + s * .84),
                   (x + s * .28, y + s * .84)], fill=c)
        d.rectangle([x + s * .28, y + s * .24, x + s * .54, y + s * .29], fill=BG)


def dim(col, k=0.55): return tuple(int(v * k) for v in col)


# Right: mock of the Not owned section.
px0, py0, px1, py1 = 640, 34, 1262, 338
d.rectangle([px0, py0, px1, py1], fill=PANEL, outline=EDGE)
d.rectangle([px0, py0, px1, py0 + 32], fill=CARD)
d.text((px0 + 12, py0 + 7), "NOT OWNED", font=label, fill=TEXT)
d.text((px1 - 86, py0 + 8), "24 items", font=tiny, fill=DIM)

cards = [
    ("sword", "Mithril Sword", "Smithing", (164, 196, 230)),
    ("shield", "Adamant Shield", "Smithing", (120, 196, 140)),
    ("helm", "Rune Helmet", "Smithing", (110, 200, 214)),
    ("sword", "Mithril Scimitar", "Monster drop", (150, 180, 220)),
    ("boots", "Rune Boots", "Chest", (110, 200, 214)),
    ("boots", "Climbing Boots", "Shop", (196, 160, 120)),
]
cw, ch, gap = 196, 46, 6
gx, gy = px0 + 10, py0 + 42
for i, (k, name, src, col) in enumerate(cards):
    cx = gx + (i % 3) * (cw + gap)
    cy = gy + (i // 3) * (ch + gap)
    sel = i == 1
    d.rectangle([cx, cy, cx + cw, cy + ch], fill=CARD_SEL if sel else CARD, outline=GOLD if sel else EDGE)
    d.rectangle([cx + 5, cy + 5, cx + 41, cy + 41], fill=(30, 34, 43))
    icon(k, cx + 5, cy + 5, 36, col if sel else dim(col))
    d.text((cx + 48, cy + 5), name, font=smallb, fill=TEXT if sel else DIM)
    d.text((cx + 48, cy + 25), src, font=tiny, fill=GOLD if sel else dim(DIM, 0.9))

# Detail panel for the selected card.
dy = gy + 2 * (ch + gap) + 4
d.rectangle([gx, dy, px1 - 10, py1 - 10], fill=(28, 32, 41), outline=EDGE)
d.text((gx + 12, dy + 8), "WHERE IT COMES FROM", font=label, fill=DIM)


def button(x, y, text, col):
    w = 60
    d.rectangle([x, y, x + w, y + 26], fill=col)
    tw = d.textlength(text, font=smallb)
    d.text((x + (w - tw) / 2, y + 3), text, font=smallb, fill=(16, 18, 22))


rows = [
    ("Smithing", "Adamant Bar", "(have 1)", "Go", GREEN),
    ("Shop", "GP", "", "Buy", GOLD),
    ("Chest", "Drop chance", "", "Open", GOLD),
]
ry = dy + 34
for name, cost, have, btn, col in rows:
    d.text((gx + 12, ry + 3), name, font=small, fill=TEXT)
    cx = gx + 180
    d.text((cx, ry + 3), cost, font=small, fill=RED if have else DIM)
    if have:
        d.text((cx + d.textlength(cost, font=small) + 8, ry + 3), have, font=small, fill=RED)
    button(px1 - 84, ry, btn, col)
    ry += 32

img.save(OUT)
print(OUT)
