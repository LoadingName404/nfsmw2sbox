// Vuelca cada función decompilada a un .c: <salida>/<Clase o _global>/<dirección>_<nombre>.c, más index.tsv
// (dirección, tamaño, nombre completo, archivo). Decompila en paralelo.
// Uso (postScript): ExportDecomp.java <carpeta de salida> [filtro de nombre, regex opcional]
// @category NFSMW

import java.io.File;
import java.io.PrintWriter;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.regex.Pattern;

import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileOptions;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.decompiler.parallel.DecompileConfigurer;
import ghidra.app.decompiler.parallel.DecompilerCallback;
import ghidra.app.decompiler.parallel.ParallelDecompiler;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Program;

public class ExportDecomp extends GhidraScript {
	static String safe(String s) {
		s = s.replaceAll("[^A-Za-z0-9_.~\\-]", "_");
		return s.length() > 80 ? s.substring(0, 80) : s;
	}

	@Override
	protected void run() throws Exception {
		String[] args = getScriptArgs();
		File out = new File(args.length > 0 ? args[0] : "speed_decomp");
		Pattern filter = args.length > 1 ? Pattern.compile(args[1]) : null;
		out.mkdirs();

		List<Function> funcs = new ArrayList<>();
		for (Function f : currentProgram.getFunctionManager().getFunctions(true)) {
			if (f.isThunk() || f.isExternal()) continue;
			if (filter != null && !filter.matcher(f.getName(true)).find()) continue;
			funcs.add(f);
		}
		println("ExportDecomp: " + funcs.size() + " funciones -> " + out.getAbsolutePath());

		DecompileConfigurer conf = d -> {
			DecompileOptions o = new DecompileOptions();
			o.grabFromProgram(currentProgram);
			d.setOptions(o);
			d.toggleCCode(true);
			d.toggleSyntaxTree(false);
			d.setSimplificationStyle("decompile");
		};

		List<String> index = Collections.synchronizedList(new ArrayList<>());
		DecompilerCallback<Void> cb = new DecompilerCallback<>(currentProgram, conf) {
			@Override
			public Void process(DecompileResults res, ghidra.util.task.TaskMonitor m) throws Exception {
				Function f = res.getFunction();
				String ns = f.getParentNamespace().isGlobal() ? "_global" : safe(f.getParentNamespace().getName(true));
				String addr = f.getEntryPoint().toString();
				String rel = ns + "/" + addr + "_" + safe(f.getName()) + ".c";
				File file = new File(out, rel);
				file.getParentFile().mkdirs();
				String code = res.decompileCompleted() && res.getDecompiledFunction() != null
					? res.getDecompiledFunction().getC() : "// no se pudo decompilar: " + res.getErrorMessage() + "\n";
				try (PrintWriter w = new PrintWriter(file, "UTF-8")) {
					w.println("// " + f.getName(true) + " @ " + addr + " (" + f.getBody().getNumAddresses() + " bytes)");
					w.println("// firma: " + f.getSignature().getPrototypeString());
					w.print(code);
				}
				index.add(addr + "\t" + f.getBody().getNumAddresses() + "\t" + f.getName(true) + "\t" + rel);
				return null;
			}
		};
		cb.setTimeout(60);
		try {
			ParallelDecompiler.decompileFunctions(cb, funcs, monitor);
		}
		finally {
			cb.dispose();
		}
		Collections.sort(index);
		try (PrintWriter w = new PrintWriter(new File(out, filter == null ? "index.tsv" : "index_parcial.tsv"), "UTF-8")) {
			w.println("direccion\ttamano\tnombre\tarchivo");
			for (String s : index) w.println(s);
		}
		println("ExportDecomp: listo, " + index.size() + " archivos");
	}
}
