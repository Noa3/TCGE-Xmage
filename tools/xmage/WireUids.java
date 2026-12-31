import java.io.ObjectStreamClass;
import java.io.ObjectStreamField;
import java.nio.file.Files;
import java.nio.file.Path;

/** Prints, for each class named in a file, the serialVersionUID and the serialized fields the jars on the class path give it. */
public class WireUids {
    public static void main(String[] args) throws Exception {
        for (String name : Files.readAllLines(Path.of(args[0]))) {
            ObjectStreamClass cls = ObjectStreamClass.lookupAny(Class.forName(name, false, WireUids.class.getClassLoader()));
            StringBuilder line = new StringBuilder(name).append(' ').append(String.format("%016x", cls.getSerialVersionUID()));
            for (ObjectStreamField field : cls.getFields()) {
                line.append(' ').append(field.getName()).append(':')
                    .append(field.getTypeString() == null ? String.valueOf(field.getTypeCode()) : field.getTypeString());
            }
            System.out.println(line);
        }
    }
}
