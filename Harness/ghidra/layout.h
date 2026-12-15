/* The layout's structures in ORGCHART.EXE (the 1995 build), as the decompiler is told them by Decomp.java.
   A field named u_XX is not yet understood: XX is its offset in hex. Offsets are in bytes.
   docs/reverse-engineering/program.md#sizing-and-layout describes the routines that use them. */

typedef struct BoxEntry {
    int childGroup;        /* 0x00 the group below the box, or -1 */
    int u_04;
    int u_08;
    int u_0C;
    int box;               /* 0x10 the box's index, or -1 for a silent position */
    int reachRight;        /* 0x14 how far the subtree reaches right of the box's origin */
    int reachLeft;         /* 0x18 how far it reaches left */
    int slideMin;          /* 0x1C how far the group below may slide under the box: the least, */
    int slideMax;          /* 0x20 the most, */
    int slideStem;         /* 0x24 its stem when it was laid out, */
    int slide;             /* 0x28 and how far it has slid */
    int flags2C;           /* 0x2C */
    int left;              /* 0x30 the box's rectangle, in the group */
    int top;               /* 0x34 */
    int right;             /* 0x38 */
    int bottom;            /* 0x3C */
    int ownHeight;         /* 0x40 the box as measured, inside its border: its text and insets */
    int ownWidth;          /* 0x44 */
    int storedWidth;       /* 0x48 its stored size (0x0054 offsets 6 and 8) */
    int storedHeight;      /* 0x4C */
    int sharedWidth;       /* 0x50 its size as its level shares it (0x44050A) */
    int sharedHeight;      /* 0x54 */
    int gapBefore;         /* 0x58 added before the box when it is not the first */
    int u_5C;
    int lineX;             /* 0x60 where a line below the box leaves it */
    int middle;            /* 0x64 the box's middle, from its left */
    int firstRowMiddle;    /* 0x68 half its first row's height, rounded up */
    int order;             /* 0x6C */
    int u_70[8];
    int u_90;              /* 0x90 */
    int u_94;
    int textFace;          /* 0x98 what the box's fields share: -1 where they differ */
    int textSize;          /* 0x9C */
    int textStyle;         /* 0xA0 0x4000 where some are plain and some not */
    int nameFormat;        /* 0xA4 */
    int alignment;         /* 0xA8 */
    int textColour;        /* 0xAC -0x1000000 where they differ */
    int u_B0;
    int u_B4;
    int labelled;          /* 0xB8 */
    int template;          /* 0xBC the template's document object: its id, */
    int templateKind;      /* 0xC0 and kind */
    int sideObject[4];     /* 0xC4 an object on each side, or -1 */
    int sideIndex[4];      /* 0xD4 */
    int frameLeft;         /* 0xE4 the frame the box is drawn by, from its rectangle */
    int frameTop;          /* 0xE8 */
    int frameRight;        /* 0xEC */
    int frameBottom;       /* 0xF0 */
    unsigned int flags;    /* 0xF4 0x04: hidden; 0x10: its groups aren't shown; 0x80: a silent position; 0x100: groups below */
    int enclosedHeight;    /* 0xF8 */
    int wantedWidth;       /* 0xFC the width an enclosed group asks of the box, or 0 */
    int u_100;
    int levelWidth;        /* 0x104 the width its level gave it */
    int u_108;
    int frameFirstField;   /* 0x10C */
    int frameEndField;     /* 0x110 */
    int fieldCount;        /* 0x114 */
    int u_118;
    int placesSize;        /* 0x11C 0x2C a field */
    int shape;             /* 0x120 */
    double shapeRatio;     /* 0x124 */
    int shapeInset;        /* 0x12C */
    int u_130[10];
    int places[44];        /* 0x158 each field's place, 11 ints: x, y, ascent, width, height, room, row height,
                              name format, empty, labelled, label width; as many as the template has fields */
} BoxEntry;  /* 0x208 bytes */

/* A side of a group's outline: its steps down from the top, each a height and how far the subtree reaches on that
   side. The left side is at contourOffset and the right 0x40 + 8 * contourCount bytes after it; each has room for
   contourCount + 7 steps, and a merge that would need more folds the rest into the last step. */
typedef struct Step {
    int height;
    int reach;
} Step;

typedef struct Contour {
    int height;            /* 0x00 the steps' total height */
    int last;              /* 0x04 the last step in use */
    Step steps[8];         /* 0x08 */
} Contour;

/* One of a group's line segments (0x436918). */
typedef struct Segment {
    int y1;
    int x1;
    int y2;
    int x2;
    unsigned int flags;    /* 1, 2: clipped at its start, end; 0x4000; 0x2000 */
} Segment;

typedef struct Group {
    int header;            /* 0x00 class 0x65 << 16 | id */
    int u_04;
    int u_08;
    int u_0C;
    unsigned int flags;    /* 0x10 2: to be laid out again; 4: nothing below its boxes is shown; 8 */
    int stemX;             /* 0x14 */
    int lineY;             /* 0x18 */
    int left;              /* 0x1C the group's rectangle */
    int top;               /* 0x20 */
    int right;             /* 0x24 */
    int bottom;            /* 0x28 */
    int parentEntry;       /* 0x2C -1 for the root */
    int u_30;
    int style;             /* 0x34 the internal layout style */
    int errorObject;       /* 0x38 reported when the group is too big (error 0x67) */
    int level;             /* 0x3C 0 at the top; indexes the table of levels (document object 100, 0x68) */
    int u_40[3];
    int rowHeight;         /* 0x4C the height of the row's step in the contour */
    int rowRight;          /* 0x50 */
    int u_54;
    int firstLineX;        /* 0x58 */
    int lastLineX;         /* 0x5C */
    int chainLineLeft;     /* 0x60 a chain's lines' leftmost x */
    int chainLineRight;    /* 0x64 and rightmost */
    int parentOver;        /* 0x68 where the parent goes: 0 centred, 1 over the first box, 2 over the last, -1 where it was */
    int u_6C;
    int gap70;             /* 0x70 */
    int u_74;
    int gap78;             /* 0x78 */
    int boxGap;            /* 0x7C the gap kept between neighbouring boxes */
    int gap80;             /* 0x80 */
    int gap84;             /* 0x84 */
    int u_88;
    int count;             /* 0x8C boxes in the group */
    int u_90;              /* 0x90 subtracted from the count */
    int contourCount;      /* 0x94 */
    int lineCount;         /* 0x98 */
    int segmentRoom;       /* 0x9C how many segments the block has room for */
    int linesOffset;       /* 0xA0 the line segments' offset from the block */
    int contourOffset;     /* 0xA4 the contour's offset from the block */
    int u_A8[7];
    int entryOffset[1];    /* 0xC4 each box entry's offset from the block */
} Group;
