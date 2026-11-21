// Vuelca el desensamblado de las funciones cuyo nombre completo o dirección coincida con un regex.
// Uso (postScript): DumpDisasm.java <archivo de salida> <regex>[~<regex>...]
// (varios separados por ~: los .bat de Ghidra cortan en `|`, `,` y `;`)
// Sirve cuando el decompilador pierde el `this` (ECX) de una llamada __thiscall a una tabla global.
// @category NFSMW

import java.io.PrintWriter;
import java.util.regex.Pattern;

import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;

public class DumpDisasm extends GhidraScript {
	@Override
	protected void run() throws Exception {
		String[] args = getScriptArgs();
		String[] parts = args[1].split("~");
		Pattern[] filters = new Pattern[parts.length];
		for (int i = 0; i < parts.length; i++) filters[i] = Pattern.compile(parts[i]);
		try (PrintWriter w = new PrintWriter(args[0], "UTF-8")) {
			for (Function f : currentProgram.getFunctionManager().getFunctions(true)) {
				if (f.isThunk() || f.isExternal()) continue;
				String addr = f.getEntryPoint().toString();
				boolean ok = false;
				for (Pattern p : filters) ok |= p.matcher(f.getName(true)).find() || p.matcher(addr).find();
				if (!ok) continue;
				w.println("==== " + addr + " " + f.getName(true));
				for (Instruction ins : currentProgram.getListing().getInstructions(f.getBody(), true)) {
					w.println(ins.getAddress() + "  " + ins.toString());
				}
			}
		}
	}
}
