"""
505대대 '돌격하는 기사' 문장을 참고 그림에서 따서 다시 그림 → Assets/Resources/Tank/knight_505.png
 - 참고 그림의 색 영역(검은 말·기사 / 초록 마갑 / 빨간 깃털·창 깃발)을 나눠 크게 키운 뒤 가장자리를 매끈하게 다듬음
 - 살짝 변형: 전차 앞쪽(오른쪽)으로 달리게 좌우 반전, 색은 빛바랜 야전 도색 톤(올리브 초록·탁한 빨강·검정),
   바깥에 바랜 흰 테두리, 전체를 조금 더 굵고 단순하게
사용: python Tools/trace_knight_emblem.py <참고 그림 경로>
"""
import os, sys
from PIL import Image, ImageFilter, ImageChops

SRC = sys.argv[1]
UP = 10                                   # 키우는 배율
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Tank", "knight_505.png")

BLACK = (24, 24, 22, 255)
GREEN = (74, 92, 58, 255)                 # 빛바랜 올리브 초록
RED = (150, 44, 34, 255)                  # 탁한 빨강
HALO = (232, 228, 214, 255)               # 바랜 흰 테두리

im = Image.open(SRC).convert("RGBA")
w, h = im.size
px = im.load()
masks = {k: Image.new("L", (w, h), 0) for k in ("ink", "green", "red")}
mp = {k: v.load() for k, v in masks.items()}
for y in range(h):
    for x in range(w):
        r, g, b, a = px[x, y]
        if a < 40 or (r > 215 and g > 215 and b > 215):
            continue                                            # 배경
        mp["ink"][x, y] = 255                                   # 모양 전체
        if r > 150 and g < 120 and b < 120:
            mp["red"][x, y] = 255
        elif g > r + 15 and g > b:
            mp["green"][x, y] = 255


def smooth(m, blur, thr=128, grow=0, clean=0):
    if clean:   # 작은 점·얼룩 제거 (열림 연산)
        m = m.filter(ImageFilter.MinFilter(clean)).filter(ImageFilter.MaxFilter(clean))
    m = m.resize((w * UP, h * UP), Image.BICUBIC)
    m = m.filter(ImageFilter.GaussianBlur(blur))
    m = m.point(lambda v: 255 if v >= thr else 0)
    if grow:
        m = m.filter(ImageFilter.MaxFilter(grow))
    return m.filter(ImageFilter.GaussianBlur(1.2))             # 가장자리 부드럽게


ink = smooth(masks["ink"], 9, thr=105, grow=3)                  # 조금 굵고 단순하게, 계단 없이
green = smooth(masks["green"], 10, clean=3)
red = smooth(masks["red"], 6, thr=70)   # 창 깃발이 사라지지 않게 (작은 점은 흐림으로 정리)
green = ImageChops.multiply(green, ink); red = ImageChops.multiply(red, ink)

W, H = ink.size
out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
halo = ink.filter(ImageFilter.MaxFilter(29)).filter(ImageFilter.GaussianBlur(1.5))
out.paste(HALO, (0, 0), halo)
out.paste(BLACK, (0, 0), ink)
out.paste(GREEN, (0, 0), green)
out.paste(RED, (0, 0), red)

out = out.transpose(Image.FLIP_LEFT_RIGHT)                      # 오른쪽(전차 앞)으로 달리게
b = out.getbbox(); p = 16
out = out.crop((max(0, b[0] - p), max(0, b[1] - p), min(W, b[2] + p), min(H, b[3] + p)))
scale = 520 / out.height
out = out.resize((int(out.width * scale), 520), Image.LANCZOS)
out.save(OUT)
print(OUT, out.size)
