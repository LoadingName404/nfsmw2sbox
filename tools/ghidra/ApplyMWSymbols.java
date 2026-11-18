// Aplica re/symbols.tsv (tools/ghidra/make_symbols_tsv.py) antes del autoanálisis: crea funciones con su tamaño
// conocido y pone los nombres de IDA. Los nombres MSVC (?f@Clase@@...) los demanglea luego el analizador de Ghidra.
// Uso (preScript): ApplyMWSymbols.java <ruta a symbols.tsv>
// @category NFSMW

import java.io.BufferedReader;
import java.io.FileReader;

import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.address.AddressSet;
import ghidra.program.model.listing.Function;
import ghidra.program.model.symbol.Namespace;
import ghidra.program.model.symbol.SourceType;
import ghidra.program.model.symbol.SymbolTable;
import ghidra.app.util.NamespaceUtils;

public class ApplyMWSymbols extends GhidraScript {
	@Override
	protected void run() throws Exception {
		String path = getScriptArgs().length > 0 ? getScriptArgs()[0] : askFile("symbols.tsv", "OK").getAbsolutePath();
		SymbolTable st = currentProgram.getSymbolTable();
		int funcs = 0, labels = 0, fails = 0;
		try (BufferedReader r = new BufferedReader(new FileReader(path))) {
			String line;
			while ((line = r.readLine()) != null) {
				if (monitor.isCancelled()) break;
				String[] c = line.split("\t", -1);
				if (c.length < 5) continue;
				Address a = toAddr(Long.parseLong(c[0], 16));
				long size = Long.parseLong(c[1], 16);
				boolean isFunc = c[2].equals("1");
				String ns = c[3], name = c[4];
				try {
					if (isFunc && getFunctionAt(a) == null && currentProgram.getMemory().contains(a)) {
						CreateFunctionCmd cmd = size > 0
							? new CreateFunctionCmd(null, a, new AddressSet(a, a.add(size - 1)), SourceType.IMPORTED)
							: new CreateFunctionCmd(a);
						if (cmd.applyTo(currentProgram)) funcs++;
					}
					if (name.isEmpty()) continue;
					Namespace parent = ns.isEmpty() ? currentProgram.getGlobalNamespace()
						: NamespaceUtils.createNamespaceHierarchy(ns, null, currentProgram, SourceType.IMPORTED);
					Function f = getFunctionAt(a);
					if (f != null) f.setParentNamespace(parent);
					if (f != null) f.setName(name, SourceType.IMPORTED);
					else st.createLabel(a, name, parent, SourceType.IMPORTED).setPrimary();
					labels++;
				}
				catch (Exception e) {
					fails++;
				}
			}
		}
		println("ApplyMWSymbols: " + funcs + " funciones creadas, " + labels + " nombres, " + fails + " fallos");
	}
}
