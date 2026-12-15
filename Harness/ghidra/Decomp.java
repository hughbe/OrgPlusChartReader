// Decompiles the functions whose addresses are listed in the file given as the script's argument, one C file each.
import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.*;
import ghidra.program.model.listing.*;
import ghidra.program.model.address.*;
import ghidra.app.cmd.function.CreateFunctionCmd;
import java.io.*;
import java.nio.file.*;
import java.util.*;

public class Decomp extends GhidraScript {
    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        List<String> addrs = Files.readAllLines(Paths.get(args[0]));
        File outDir = new File(args[1]);
        outDir.mkdirs();
        DecompInterface d = new DecompInterface();
        d.openProgram(currentProgram);
        for (String a : addrs) {
            a = a.trim();
            if (a.isEmpty()) continue;
            Address at = toAddr(Long.parseLong(a.replace("0x", ""), 16));
            Function f = getFunctionAt(at);
            if (f == null) {
                new CreateFunctionCmd(at).applyTo(currentProgram);
                f = getFunctionAt(at);
            }
            if (f == null) { println("no function at " + a); continue; }
            DecompileResults r = d.decompileFunction(f, 120, monitor);
            String c = r.decompileCompleted() ? r.getDecompiledFunction().getC() : ("// failed: " + r.getErrorMessage());
            Files.write(new File(outDir, String.format("%08x.c", at.getOffset())).toPath(), c.getBytes());
        }
        println("done " + addrs.size());
    }
}
