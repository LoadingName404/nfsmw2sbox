// Desensambla y decompila el código x86 de un módulo AEMS (.abk importado como binario crudo en la base 0).
// Uso (postScript): AemsModule.java <archivo de salida> <offset hex de pcode>[~<offset>...]
// Las llamadas a primitivas de AEMS (sndaemsfuncs) quedan como "call 0x0+N": tools/ghidra/aems_module.py las nombra.
// @category NFSMW

import java.io.PrintWriter;

import ghidra.app.cmd.disassemble.DisassembleCommand;
import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;

public class AemsModule extends GhidraScript {
	@Override
	protected void run() throws Exception {
		String[] args = getScriptArgs();
		DecompInterface dec = new DecompInterface();
		dec.openProgram(currentProgram);
		try (PrintWriter w = new PrintWriter(args[0], "UTF-8")) {
			for (String off : args[1].split("~")) {
				Address a = toAddr(Long.parseLong(off, 16));
				new DisassembleCommand(a, null, true).applyTo(currentProgram, monitor);
				Function f = getFunctionAt(a);
				if (f == null) f = createFunction(a, "module_" + off);
				w.println("==== " + a);
				if (f != null) {
					for (Instruction ins : currentProgram.getListing().getInstructions(f.getBody(), true))
						w.println(ins.getAddress() + "  " + ins.toString());
					DecompileResults r = dec.decompileFunction(f, 120, monitor);
					w.println("---- decompilado");
					w.println(r.decompileCompleted() ? r.getDecompiledFunction().getC() : r.getErrorMessage());
				}
			}
		}
	}
}
