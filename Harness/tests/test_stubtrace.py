"""orgharness.stubtrace: the harness's answers that reach a saved chart."""

from orgharness import stubtrace


def test_stub_answers_are_followed_to_the_saved_fields():
    trace, result = stubtrace.run("Font/FaceArial")
    assert result.get("saved"), result.get("error")
    reached = stubtrace.reach(trace, result["saved"])

    def fields(stub):
        return {(rid, off) for (rid, _), offs in reached[stub].fields.items() for off in offs}

    # the font table is written from the program's list of installed fonts
    assert {(0x0025, o) for o in range(2, 8)} <= fields("EnumFontFamiliesExA")
    assert (0x009C, 2) in fields("EnumFontFamiliesExA")
    # the page setup's printer is WIN.INI's default printer, and its anchor x comes from text measurement
    assert (0x0022, 44) in fields("GetProfileStringA")
    assert {(0x0022, o) for o in range(36, 40)} <= fields("GetTextExtentPointA")
    # the screen's resolution and the system colours reach nothing saved
    assert "GetDeviceCaps" not in reached and "GetSysColor" not in reached
