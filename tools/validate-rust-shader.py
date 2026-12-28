"""Compile/link the pulse extension with installed game GLSL in a hidden WGL context.

Run the offline .NET suite first to export the injected fragment source. Windows
only, standard Python library only; no game window or save is opened.
"""
import ctypes as c
from ctypes import wintypes as w
import os
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
GAME = Path(os.environ.get("VINTAGE_STORY") or Path(os.environ["APPDATA"]) / "Vintagestory-1.23.0-pre.4") / "assets/game"


class PixelFormat(c.Structure):
    _fields_ = [("nSize", w.WORD), ("nVersion", w.WORD), ("dwFlags", w.DWORD)] + [
        (name, c.c_ubyte) for name in ("iPixelType", "cColorBits", "cRedBits", "cRedShift", "cGreenBits",
        "cGreenShift", "cBlueBits", "cBlueShift", "cAlphaBits", "cAlphaShift", "cAccumBits", "cAccumRedBits",
        "cAccumGreenBits", "cAccumBlueBits", "cAccumAlphaBits", "cDepthBits", "cStencilBits", "cAuxBuffers",
        "iLayerType", "bReserved")] + [(name, w.DWORD) for name in ("dwLayerMask", "dwVisibleMask", "dwDamageMask")]


def bind(lib, name, result, *args):
    fn = getattr(lib, name)
    fn.restype, fn.argtypes = result, args
    return fn


user, gdi, gl = c.WinDLL("user32"), c.WinDLL("gdi32"), c.WinDLL("opengl32")
window = bind(user, "CreateWindowExW", w.HWND, w.DWORD, w.LPCWSTR, w.LPCWSTR, w.DWORD,
              c.c_int, c.c_int, c.c_int, c.c_int, w.HWND, w.HMENU, w.HINSTANCE, c.c_void_p)(
                  0, "STATIC", "Sea Monsters shader validation", 0, 0, 0, 1, 1, None, None, None, None)
assert window, "Could not create hidden context window"
dc = bind(user, "GetDC", w.HDC, w.HWND)(window)
fmt = PixelFormat()
fmt.nSize, fmt.nVersion, fmt.dwFlags, fmt.cColorBits, fmt.cDepthBits = c.sizeof(fmt), 1, 0x24, 24, 24
index = bind(gdi, "ChoosePixelFormat", c.c_int, w.HDC, c.POINTER(PixelFormat))(dc, c.byref(fmt))
assert index and bind(gdi, "SetPixelFormat", w.BOOL, w.HDC, c.c_int, c.POINTER(PixelFormat))(dc, index, c.byref(fmt))
context = bind(gl, "wglCreateContext", w.HANDLE, w.HDC)(dc)
assert context and bind(gl, "wglMakeCurrent", w.BOOL, w.HDC, w.HANDLE)(dc, context)
getproc = bind(gl, "wglGetProcAddress", c.c_void_p, c.c_char_p)


def proc(name, result, *args):
    pointer = getproc(name.encode())
    assert pointer and pointer not in (1, 2, 3, c.c_void_p(-1).value), name
    return c.WINFUNCTYPE(result, *args)(pointer)


create_shader = proc("glCreateShader", c.c_uint, c.c_uint)
shader_source = proc("glShaderSource", None, c.c_uint, c.c_int, c.POINTER(c.c_char_p), c.c_void_p)
compile_shader = proc("glCompileShader", None, c.c_uint)
shader_info = proc("glGetShaderiv", None, c.c_uint, c.c_uint, c.POINTER(c.c_int))
shader_log = proc("glGetShaderInfoLog", None, c.c_uint, c.c_int, c.c_void_p, c.c_char_p)
delete_shader = proc("glDeleteShader", None, c.c_uint)
create_program = proc("glCreateProgram", c.c_uint)
attach = proc("glAttachShader", None, c.c_uint, c.c_uint)
link = proc("glLinkProgram", None, c.c_uint)
program_info = proc("glGetProgramiv", None, c.c_uint, c.c_uint, c.POINTER(c.c_int))
program_log = proc("glGetProgramInfoLog", None, c.c_uint, c.c_int, c.c_void_p, c.c_char_p)
delete_program = proc("glDeleteProgram", None, c.c_uint)


def expand(code, seen=None):
    seen = set() if seen is None else seen
    def include(match):
        name = match[1]
        if name in seen:
            return ""
        seen.add(name)
        return expand((GAME / "shaderincludes" / name).read_text(), seen)
    return re.sub(r"^\s*#include\s+([^\s]+)\s*$", include, code, flags=re.M)


def compile_stage(stage, text, defines):
    text = expand(text).replace("#version 330 core", "#version 330 core\n" + defines)
    shader = create_shader(stage)
    encoded = c.c_char_p(text.encode())
    shader_source(shader, 1, c.byref(encoded), None)
    compile_shader(shader)
    success = c.c_int()
    shader_info(shader, 0x8B81, c.byref(success))
    if not success.value:
        log = c.create_string_buffer(32768)
        shader_log(shader, len(log), None, log)
        raise RuntimeError(log.value.decode(errors="replace"))
    return shader


try:
    version = bind(gl, "glGetString", c.c_char_p, c.c_uint)(0x1F02).decode()
    print("OpenGL:", version)
    vertex = (GAME / "shaders/entityanimated.vsh").read_text()
    fragment = (ROOT / "tools/art/pulse-entityshader-test.fsh").read_text()
    for oit, ssao, shadows, shiny in ((0, 0, 0, 0), (0, 1, 2, 1), (1, 0, 1, 1)):
        defines = "\n".join(f"#define {k} {v}" for k, v in {
            "USEOIT": oit, "SSAOLEVEL": ssao, "SHADOWQUALITY": shadows, "SHINYEFFECT": shiny,
            "NORMALVIEW": 0, "MAXANIMATEDELEMENTS": 46, "DYNLIGHTS": 0}.items()) + "\n"
        vs, fs = compile_stage(0x8B31, vertex, defines), compile_stage(0x8B30, fragment, defines)
        program = create_program()
        attach(program, vs)
        attach(program, fs)
        link(program)
        success = c.c_int()
        program_info(program, 0x8B82, c.byref(success))
        if not success.value:
            log = c.create_string_buffer(32768)
            program_log(program, len(log), None, log)
            raise RuntimeError(log.value.decode(errors="replace"))
        delete_program(program)
        delete_shader(vs)
        delete_shader(fs)
        print(f"PASS GLSL compile/link: OIT={oit}, SSAO={ssao}, shadows={shadows}, reflections={shiny}")
finally:
    bind(gl, "wglMakeCurrent", w.BOOL, w.HDC, w.HANDLE)(None, None)
    bind(gl, "wglDeleteContext", w.BOOL, w.HANDLE)(context)
    bind(user, "ReleaseDC", c.c_int, w.HWND, w.HDC)(window, dc)
    bind(user, "DestroyWindow", w.BOOL, w.HWND)(window)
