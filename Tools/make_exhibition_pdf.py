# 졸업 전시 작품 설명서 PDF (A4 1쪽): 제목 → 학번·이름 → 타이틀 사진 → 작품 설명
# 실행: python Tools/make_exhibition_pdf.py  →  Exhibition/TheLastTiger_작품설명.pdf
import os
from PIL import Image
from reportlab.lib.pagesizes import A4
from reportlab.lib.units import mm
from reportlab.lib import colors
from reportlab.lib.styles import ParagraphStyle
from reportlab.lib.enums import TA_LEFT, TA_CENTER, TA_RIGHT
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import (BaseDocTemplate, PageTemplate, Frame, Paragraph, Spacer,
                                Image as RLImage, PageBreak, KeepTogether)

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(ROOT, "Exhibition")
PHOTO = os.path.join(OUT_DIR, "title_20261201_202306.png")
OUT = os.path.join(OUT_DIR, "TheLastTiger_작품설명.pdf")
STUDENT = "C177014  반욱현"

pdfmetrics.registerFont(TTFont("KR", r"C:\Windows\Fonts\malgun.ttf"))
pdfmetrics.registerFont(TTFont("KRB", r"C:\Windows\Fonts\malgunbd.ttf"))
pdfmetrics.registerFont(TTFont("KRL", r"C:\Windows\Fonts\malgunsl.ttf"))
from reportlab.lib.fonts import addMapping
addMapping("KR", 0, 0, "KR"); addMapping("KR", 1, 0, "KRB"); addMapping("KR", 0, 1, "KR"); addMapping("KR", 1, 1, "KRB")

INK = colors.HexColor("#1d1d1b")
DIM = colors.HexColor("#6b6862")
ACC = colors.HexColor("#8a6d2b")   # 바랜 황동색

S = {
    "title": ParagraphStyle("title", fontName="KRB", fontSize=26, leading=31, textColor=INK, alignment=TA_CENTER),
    "sub": ParagraphStyle("sub", fontName="KR", fontSize=12.5, leading=17, textColor=ACC, spaceAfter=2, alignment=TA_CENTER),
    "student": ParagraphStyle("student", fontName="KRB", fontSize=11, leading=15, textColor=DIM, spaceAfter=8, alignment=TA_RIGHT),
    "lead": ParagraphStyle("lead", fontName="KRB", fontSize=11.5, leading=18, textColor=INK, spaceAfter=6, alignment=TA_CENTER),
    "body": ParagraphStyle("body", fontName="KR", fontSize=10, leading=15.5, textColor=INK, spaceAfter=6),
    "quote": ParagraphStyle("quote", fontName="KRB", fontSize=10.5, leading=16, textColor=INK, leftIndent=4 * mm, spaceBefore=1, spaceAfter=7),
    "h": ParagraphStyle("h", fontName="KRB", fontSize=11, leading=15, textColor=ACC, spaceBefore=6, spaceAfter=4),
    "li": ParagraphStyle("li", fontName="KR", fontSize=9.5, leading=13.8, textColor=INK, leftIndent=10, bulletIndent=0),
    "note": ParagraphStyle("note", fontName="KRL", fontSize=8.5, leading=12.5, textColor=DIM),
}

W, H = A4
M = 17 * mm

def footer(c, doc):
    c.saveState()
    c.setStrokeColor(colors.HexColor("#c9c3b6")); c.setLineWidth(0.5)
    c.line(M, 14 * mm, W - M, 14 * mm)
    c.setFont("KR", 8.5); c.setFillColor(DIM)
    c.drawString(M, 9.5 * mm, "The Last Tiger — 최후의 티거")
    c.drawRightString(W - M, 9.5 * mm, f"{STUDENT}   ·   {doc.page}")
    c.restoreState()

def photo_flowable(width):
    im = Image.open(PHOTO).convert("RGB")
    tmp = os.path.join(OUT_DIR, "_photo_print.jpg")
    im.thumbnail((3000, 3000)); im.save(tmp, quality=92)
    w, h = im.size
    return RLImage(tmp, width=width, height=width * h / w), tmp

def build():
    doc = BaseDocTemplate(OUT, pagesize=A4, leftMargin=M, rightMargin=M, topMargin=15 * mm, bottomMargin=20 * mm,
                          title="The Last Tiger — 최후의 티거 작품 설명", author=STUDENT)
    frame = Frame(M, 20 * mm, W - 2 * M, H - 35 * mm, id="f", leftPadding=0, rightPadding=0, topPadding=0, bottomPadding=0)
    doc.addPageTemplates([PageTemplate(id="p", frames=[frame], onPage=footer)])
    cw = W - 2 * M
    img, tmp = photo_flowable(cw)

    st = []
    # ── 1쪽: 작품 설명 ──
    # 순서: 제목 → 학번·이름 → 사진 → 설명
    st += [Paragraph("The Last Tiger — 최후의 티거", S["title"]),
           Paragraph("1944년, 마지막 티거의 전차장이 되다", S["sub"]),
           Paragraph(STUDENT, S["student"]),
           img, Spacer(1, 4 * mm),
           Paragraph("제2차 세계대전, 무너지는 동부전선 한가운데.<br/>후퇴하는 아군을 위해 끝까지 버텨야 하는 티거 한 대. 당신은 그 전차의 전차장입니다.", S["lead"])]
    body = [
        "1944년 6월, 소련군의 바그라티온 작전으로 독일 중부집단군은 순식간에 무너졌습니다. 7월 12일 민스크 서쪽, 제5기갑사단 전투단의 티거 한 대에 마지막 명령이 내려집니다.",
        ("quote", "“후퇴하는 아군을 위해, 이곳에서 시간을 벌어라.”"),
        "플레이어는 개전 초부터 싸워 온 노련한 전차장이 되어 포수·장전수·조종수·무전수, 네 명의 승무원을 이끕니다. 숲 너머에서는 소련군 전차들이 끝없이 밀려오고, 적은 갈수록 강해집니다. 적을 먼저 찾아내고, 어떤 포탄을 쓸지, 어디서 싸우고 언제 물러설지를 판단하는 것은 모두 전차장인 플레이어의 몫입니다.",
        "포탄 하나하나는 실제 탄도와 장갑 관통 계산을 따릅니다. 맞은 각도에 따라 튕겨 나가거나 장갑에 막히고, 관통하면 장갑 안쪽에서 쏟아진 파편이 부품과 승무원을 다치게 합니다. 승무원이 쓰러지면 다른 승무원을 그 자리로 옮기고, 부서진 부품을 고치고, 불을 끄고, 다친 승무원을 치료하며 전차를 끝까지 싸울 수 있는 상태로 지켜내야 합니다.",
        "이 작품은 “강한 전차”를 조종하는 쾌감보다, 무너지는 전선 한가운데서 승무원을 이끌고 끝까지 버텨야 했던 한 전차장의 긴장과 책임을 체험하게 하는 것을 목표로 했습니다.",
    ]
    st += [Paragraph(t[1], S["quote"]) if isinstance(t, tuple) else Paragraph(t, S["body"]) for t in body]
    feats = [
        "<b>1인칭 전차장 시점</b> — 해치 밖에서 쌍안경으로, 해치 안에서 관측창으로",
        "<b>실제에 가까운 포탄 물리</b> — 관통력, 경사 장갑, 도탄, 장갑 파편",
        "<b>생생한 전차 내부</b> — 포탄을 장전하고 쏠 때마다 함께 움직이는 승무원과 주포",
        "<b>승무원 지휘</b> — 자리 교대, 부품 수리, 화재 진압, 부상자 치료",
        "<b>역사 고증</b> — 바그라티온 작전과 당시 실제 전차·탄약",
    ]
    st.append(KeepTogether([Paragraph("주요 특징", S["h"])] + [Paragraph(f, S["li"], bulletText="·") for f in feats]))
    st += [Spacer(1, 1.5 * mm),
           Paragraph("※ 바그라티온 작전(1944)의 실제 역사를 바탕으로 한 가상의 전투입니다. 마이크로 승무원에게 음성 명령을 내릴 수도 있습니다.<br/>"
                     "Unity 2022.3 (URP), C#", S["note"])]

    doc.build(st)
    os.remove(tmp)
    print("saved", OUT)

if __name__ == "__main__":
    build()
