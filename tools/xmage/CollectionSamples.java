import java.io.ByteArrayOutputStream;
import java.io.ObjectOutputStream;
import java.util.*;
import java.util.concurrent.*;

/** Writes one line per collection class of the Java library: its case name and "a", "b" (or a=1, b=2) in Java's own bytes. */
public class CollectionSamples {
    enum Letter { a, b }

    static void line(String name, Object value) throws Exception {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        try (ObjectOutputStream out = new ObjectOutputStream(bytes)) { out.writeObject(value); }
        System.out.println(name + "\t" + Base64.getEncoder().encodeToString(bytes.toByteArray()));
    }

    public static void main(String[] args) throws Exception {
        List<String> two = new ArrayList<>(List.of("a", "b"));
        Map<String, String> pairs = new LinkedHashMap<>();
        pairs.put("a", "1");
        pairs.put("b", "2");

        line("items2 ArrayList", two);
        line("items2 LinkedList", new LinkedList<>(two));
        line("items2 Arrays.asList", Arrays.asList("a", "b"));
        line("items2 List.of", List.of("a", "b"));
        line("items2 List.of ArrayList", List.copyOf(List.of("a", "b")));
        line("items2 Stream.toList", two.stream().toList());
        line("items2 unmodifiableList", Collections.unmodifiableList(two));
        line("items2 unmodifiableList LinkedList", Collections.unmodifiableList(new LinkedList<>(two)));
        line("items2 unmodifiableCollection", Collections.unmodifiableCollection(two));
        line("items2 synchronizedList", Collections.synchronizedList(two));
        line("items2 checkedList", Collections.checkedList(two, String.class));
        line("items2 CopyOnWriteArrayList", new CopyOnWriteArrayList<>(two));
        line("items2 CopyOnWriteArraySet", new CopyOnWriteArraySet<>(two));
        line("items2 ArrayDeque", new ArrayDeque<>(two));
        line("items2 Vector", new Vector<>(two));
        line("items2 HashSet", new HashSet<>(two));
        line("items2 LinkedHashSet", new LinkedHashSet<>(two));
        line("items2 TreeSet", new TreeSet<>(two));
        line("items2 Set.of", Set.of("a", "b"));
        line("items2 unmodifiableSet", Collections.unmodifiableSet(new LinkedHashSet<>(two)));
        line("items2 synchronizedSet", Collections.synchronizedSet(new LinkedHashSet<>(two)));
        Set<String> keys = ConcurrentHashMap.newKeySet();
        keys.addAll(two);
        line("items2 ConcurrentHashMap.newKeySet", keys);
        Set<String> fromMap = Collections.newSetFromMap(new HashMap<>());
        fromMap.addAll(two);
        line("items2 newSetFromMap", fromMap);
        line("items2 EnumSet", EnumSet.allOf(Letter.class));
        line("items2 String[]", new String[] {"a", "b"});
        line("items1 singletonList", Collections.singletonList("a"));
        line("items1 singleton", Collections.singleton("a"));
        line("items1 List.of one", List.of("a"));
        line("items0 emptyList", Collections.emptyList());
        line("items0 emptySet", Collections.emptySet());
        line("items0 List.of none", List.of());
        line("items0 unmodifiableList empty", Collections.unmodifiableList(new ArrayList<>()));

        line("pairs2 HashMap", new HashMap<>(pairs));
        line("pairs2 LinkedHashMap", pairs);
        line("pairs2 TreeMap", new TreeMap<>(pairs));
        line("pairs2 Map.of", Map.of("a", "1", "b", "2"));
        line("pairs2 unmodifiableMap", Collections.unmodifiableMap(pairs));
        line("pairs2 synchronizedMap", Collections.synchronizedMap(pairs));
        line("items2 ConcurrentHashMap.values", new ConcurrentHashMap<>(Map.of("1", "a", "2", "b")).values());
        line("pairs2 ConcurrentHashMap", new ConcurrentHashMap<>(pairs));
        line("pairs2 Hashtable", new Hashtable<>(pairs));
        EnumMap<Letter, String> letters = new EnumMap<>(Letter.class);
        letters.put(Letter.a, "1");
        letters.put(Letter.b, "2");
        line("pairs2 EnumMap", letters);
        line("pairs1 singletonMap", Collections.singletonMap("a", "1"));
        line("pairs0 emptyMap", Collections.emptyMap());
        line("pairs0 Map.of none", Map.of());
    }
}
