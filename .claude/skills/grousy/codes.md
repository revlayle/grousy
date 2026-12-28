# Message codes

Every error and warning has a code (`"code"` in `grousy --json`): `E` for errors, `W` for warnings. A code
names one kind of message and is never used for another. `{}` stands for a value the message puts in: a
name, a type, a number. `{the assert's text}` is the text a program's own `assert` gives. The fix, when the
message has one, follows the problem.

The stage (`"stage"` in `--json`) is the part of a build that finds the message: `syntax` (the text),
`check` (names, types, calls, `asm` operands), `compile-time` (`const fn`, generators, `assert`), `layout`
(where things go, in registers and in memory), `platform` (a rule of the machine or the cartridge board
that the program breaks) or `write` (a rule of the program file's format). Two stages are not about the
program: `command` (the command line, `grousy run`, `grousy bench`, `grousy platform`, reading and writing
files) and `project` (`grousy.json`, `platform.json`, label formats, plug-ins). `grousy --check` stops
before layout, so it does not report messages of `layout` and `write`, nor the `platform` messages that only a
build finds (such as E0719, a wrong interrupt vector).

| Code | Stage | Message |
|---|---|---|
| E0001 | layout | '{}' must be in zero page, but it belongs to the overlay {}, whose variables are set by loading its file, and zero page is not part of the file. Use a local variable in the function that needs it, name a zero-page address (var p: ptr u8 @ $FB), or move the variable to the main file |
| E0002 | layout | '{}' must be in zero page, since it is {}, so it cannot be placed with '@ align({})'. Remove '@ align({})' |
| E0003 | layout | Zero page is full: {} need {} bytes, {} are free. Users: {}. Each must lie in one range, and the free ranges are {}.{} Declare the larger ones first, or remove '@ zp' from some of them |
| E0004 | layout | '{}' ({} bytes) would cross the end of a zero-page range at ${}. Zero-page ranges: {}. Join the ranges or reorder the variables |
| E0005 | layout | '{}' at {} overlaps '{}' at {} in '{}'. Move one of them, with '@ {} + offset' |
| E0006 | layout | {} '{}' ({}, {} bytes) is full: '{}' needs {} bytes at ${}, {} are left. Place it elsewhere or make the {} larger |
| E0007 | layout | {} {} bytes, and no program area has room for them in one piece (code is never split across areas). Areas: {}. Make an area larger, or split the code into smaller functions |
| E0008 | layout | No program area is left: the data placed with '@' fills {}. Move some of the data, or make an area larger |
| E0009 | layout | The {} ({} bytes) must be at the start of the first program area, but it does not fit in {}. Make the first area larger |
| E0010 | layout | Bank {} of '{}' needs {} bytes, but a bank has {}: {}. Move a module to another bank, or make one smaller |
| E0011 | layout | '{}' ({}) and '{}' ({}) are placed at overlapping addresses. Move one of them |
| E0012 | layout | p[i] needs the Y register, which '{}' keeps. Remove 'keeps Y' from '{}', or read the pointer outside it |
| E0013 | layout | p[i] needs the Y register, which holds a loop variable. Use 'using X' for that loop |
| E0014 | layout | No free index register: X and Y are both held, by a loop variable or a function's 'keeps'. Remove 'using' from the loop or a register from 'keeps' |
| E0015 | layout | No free index register: X and Y are both used by loop variables. Remove 'using' from one of the loops |
| E0016 | layout | '{}' is an interrupt fn that only the CPU runs, and it saves and restores what it changes, so 'keeps' has no use. Remove 'keeps' |
| E0017 | layout | This calls a routine that can change {}, which '{}' keeps. Remove 'keeps {}' from '{}', or leave out the call |
| E0018 | layout | '{}' can change {}, which '{}' keeps. Write 'keeps {}' on '{}' if it leaves {} alone, or remove 'keeps {}' from '{}' |
| E0019 | layout | This changes {}, which '{}' keeps ('{}'). Change the statement so that it leaves {} alone, or remove 'keeps {}' from '{}' |
| E0020 | layout | An 'indexed match' needs X or Y to index its table, but both hold loop variables here. Use a plain 'match', or free a register |
| E0021 | compile-time | '{}' did not finish after {} steps (called from {}). Check its loops for one that never ends |
| E0022 | compile-time | This list did not finish after {} steps. Use a shorter range |
| E0023 | compile-time | A string is not a compile-time value. Use a list of numbers, or read the bytes from data |
| E0024 | compile-time | A struct literal is not a compile-time value. Use the value of each field, e.g. a list of numbers |
| E0025 | compile-time | Unknown member '.{}'. Use .lo and .hi of a number in a const fn |
| E0026 | compile-time | 'as' converts runtime types, which a const fn does not have. Use '& $FF' for 8-bit behavior, or round(x), floor(x), ceil(x) or trunc(x) for a real |
| E0027 | compile-time | '{}' is a label of an asm block. Pass it as an argument on the generator's call line |
| E0028 | compile-time | '{}' is not a label of this block. Use a label the block places, e.g. '{}:' |
| E0029 | compile-time | This is not a compile-time value. Use numbers, reals, bools, arrays, constants and const fn calls |
| E0030 | compile-time | '{}' is not declared. Check the spelling, or declare it |
| E0031 | compile-time | Only arrays can be indexed. Use an array, or a data table |
| E0032 | compile-time | Index {} is outside the array (length {}). Use an index from 0 to {} |
| E0033 | compile-time | This element is {}, but the list's first one is {}. Use one kind of value in a list |
| E0034 | compile-time | An array has at most 65536 elements. Use a shorter range |
| E0035 | compile-time | The step is 0, so the loop would never end. Use a step other than 0 |
| E0036 | compile-time | '!' needs a bool, not {}. Use '~' to flip the bits of an int |
| E0037 | compile-time | '~' needs an int, not {}. Use round() or floor() to make a real an int |
| E0038 | compile-time | '{}' needs a number, not {}. Use '!' to negate a bool |
| E0039 | compile-time | A label's address is decided when the program is placed, so the const fn cannot use it with '{}'. Use the label alone, plus or minus an int, or in an emit operand as .lo / .hi |
| E0040 | compile-time | '{}' works on the bits of ints. Use '{}{}' for bools |
| E0041 | compile-time | '{}' needs numbers, not {}. Use an int or a real |
| E0042 | compile-time | Division by zero. Check the divisor |
| E0043 | compile-time | The shift count is {}. Use a count from 0 to 63 |
| E0044 | compile-time | Division by zero. Check the divisor |
| E0045 | compile-time | '{}' works on ints, not reals. Use round(x), floor(x), ceil(x) or trunc(x) to make an int first |
| E0046 | compile-time | {} has no real value for these numbers. Use other values |
| E0047 | compile-time | {} gives a real too large for 64 bits. Use smaller values |
| E0048 | compile-time | {} is a real here, but needs an int. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0049 | compile-time | {} is {} here, but needs an int. Use an int value |
| E0050 | compile-time | {} needs a bool, not {}. Compare instead, e.g. 'n != 0' |
| E0051 | compile-time | {} is a real, but an int is expected. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0052 | compile-time | {} is {}, but {} is expected. Change the value, or the declared type |
| E0053 | compile-time | '{}' is a variable, not a function. Remove the () |
| E0054 | compile-time | '{}' returns no value. Give it a return type, or call it on a line of its own |
| E0055 | compile-time | len() takes one array. Pass the array, e.g. len(t) |
| E0056 | compile-time | len() needs an array. Use sizeof() for the size of a type |
| E0057 | compile-time | sizeof() takes one type name. Write e.g. sizeof(Enemy) |
| E0058 | compile-time | addr() in a const fn takes the name of a global, data or function. Write e.g. addr(buffer) |
| E0059 | compile-time | '{}' is a variable of the const fn, which has no address. Use addr() with a global, data or a function |
| E0060 | compile-time | include_bytes() can only be the value of data. Declare the data, and read it in the const fn |
| E0061 | compile-time | '{}' is not declared. Check the spelling, or declare it as a const fn |
| E0062 | compile-time | {}() takes {} argument{}, not {}. Pass {} |
| E0063 | compile-time | {}() needs a number, not {} |
| E0064 | compile-time | An array has 0 to 65536 elements, not {}. Use a smaller count |
| E0065 | compile-time | sqrt() of a negative number ({}) has no real value. Use a number of 0 or more |
| E0066 | compile-time | {}() of {} has no real value. Use a number above 0 |
| E0067 | compile-time | {}() takes two or more numbers. Pass at least two |
| E0068 | compile-time | {}() gives {}, outside the signed 64-bit range of int. Use a smaller value |
| E0069 | compile-time | '{}' emits assembly, so it returns no value. Call it on a line of its own in an asm block |
| E0070 | compile-time | '{}' takes {}, not {}. Pass {} |
| E0071 | compile-time | Const fn calls are nested more than {} deep here, through '{}'. Use a loop instead of calling '{}' from itself |
| E0072 | compile-time | '{}' ends without returning a value. Add a 'return' at its end |
| E0073 | compile-time | '{}' is declared with {} elements, but its value has {}. Write [{}; _], or give {} values |
| E0074 | compile-time | An array has 0 to 65536 elements, not {}. Use a smaller length |
| E0075 | compile-time | '{}' needs an initial value. Write 'var {}: {} = ...' |
| E0076 | compile-time | An assert condition is a bool. Write a comparison, e.g. COUNT <= 64 |
| E0077 | compile-time | This statement cannot run at compile time. Remove it from the const fn |
| E0078 | compile-time | A const fn assigns only its own variables and their elements. Declare a variable in the const fn, and return its value |
| E0079 | compile-time | '{}' is not a variable of this const fn, which changes only its own variables. Declare a local copy: 'var my_{} = {}' |
| E0080 | compile-time | '{}' is {}, which cannot be changed. Declare a variable with 'var' for a value that changes |
| E0081 | compile-time | {}() is not a generator. Name a const fn that emits assembly on this line, or use the value in an operand |
| E0082 | compile-time | '{}' is not declared. Check the spelling, or declare it as a const fn |
| E0083 | compile-time | '{}' returns a value, so it is not a generator, which emits assembly. Use its value in an operand, e.g. 'lda #{}(...)' |
| E0084 | compile-time | 'emit' adds instructions to the asm block that calls the generator, but this evaluation is not a generator call. Call the generator on a line of its own in an asm block |
| E0085 | compile-time | '{}' returns a value, so the const fns it calls cannot emit assembly. Call the generator from an asm block instead |
| E0086 | compile-time | Label '{}' is defined twice in this emit. Rename one |
| E0087 | compile-time | '{}' is not a label variable. Make one with 'var {} = label()', or write a local label '.{}:' |
| E0088 | compile-time | '{}' is not a label() value, so it cannot be placed. Make one with 'var {} = label()' |
| E0089 | compile-time | '{}' is the address of '{}', which is already placed. Use label() for a new label |
| E0090 | compile-time | '{}' is placed by the calling block. Use label() for a new label |
| E0091 | compile-time | '{}' is a label plus an offset of {}, which cannot be placed. Place the label itself, made with label() |
| E0092 | compile-time | This label() is placed twice, first at {}. Place it once |
| E0093 | compile-time | The generator emitted more than {} lines, more than fit in memory. Check its loops |
| E0094 | compile-time | Label '{}' is not defined in this emit. A generator cannot use the labels of the asm block that calls it; Pass a label() value instead |
| E0095 | compile-time | This operand is a real. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0096 | compile-time | This operand is {}, but an instruction takes a number, an address or a label. Use round() for a real number |
| E0097 | compile-time | '{}' is a runtime type. Use int; the value is checked when it leaves the const fn |
| E0098 | compile-time | '{}' is not a compile-time type. Use int, real, bool, label or an array of them |
| E0099 | compile-time | A pointer is a runtime type. Use int for an address; the value is checked when it leaves the const fn |
| E0100 | layout | '{}' is used as jmp ({}+...), and at every multiple of ${} a vector in it would start at $xxFF, where the 6502 reads it wrongly. Use a smaller alignment, or move the vector in the data |
| E0101 | layout | The variables after the program ({} bytes) must start where '{}' is at a multiple of ${}, and no program area has room for them there. Make a program area larger, or use a smaller alignment |
| E0102 | layout | '{}' is used as jmp ({}{}) and was placed so that the vector starts at $FF, where the 6502 reads it wrongly. Place it at a fixed address whose low byte is not $FF |
| E0104 | layout | The export table at {} is not in a program or reserved area. Program areas: {}; reserved: {}. Give it an address in one of them |
| E0105 | layout | '{}' at {} is in the overlay area {} ({}), but it belongs to the resident program. Fixed data in an overlay area belongs in an overlay module, which is loaded there. Move it to that module |
| E0106 | layout | '{}' at {} is not in a program or reserved area. Program areas: {}; reserved: {}. Add a "reserved" range for it to the build's "memory" in grousy.json |
| E0107 | layout | '{}' at {} overlaps the program and its variables at {}. Move '{}', or make the program smaller |
| E0108 | layout | '{}' at {} overlaps the overlay {} at {}, which is loaded there. Declare it 'volatile var {}' if the overlap is intended; otherwise name the overlay's own variable ({}.name) or move '{}' out of the overlay's area |
| E0109 | layout | '{}' at {} overlaps the variables the compiler placed in region '{}' at {}. Move '{}', or place it with the region |
| E0110 | layout | '{}' at {} overlaps the data '{}' at {}. Move one of them |
| E0111 | layout | '{}' at {} overlaps '{}' at {}, which the compiler placed in zero page. Move '{}' out of {} |
| E0112 | layout | '{}' at {} is outside the cartridge's ROM ({}), and the image cannot put bytes in RAM. Make it a 'var' with an initial value and no fixed address, which the startup code copies to RAM, or place it in ROM |
| E0113 | layout | '{}' at {} covers the reset vector (${}), which belongs to the startup code: reset sets up the machine and then calls main. Remove the data, and start the program in main |
| E0114 | layout | '{}' at {} covers the reset stub ({}), which the board '{}' needs at the end of every bank. Move the data below it |
| E0115 | layout | The {} vector (${}) points to '{}' in bank {} of the bank area '{}', but an interrupt can come with any bank selected. Call it from a resident interrupt fn through an interface its module implements, or import {} without '@ {}[{}]' |
| E0116 | write | The system file is {} bytes, but ProDOS loads it at ${} and it may reach only ${} ({} bytes). Make the program smaller, or move data out of it |
| E0117 | write | The startup code copies the program's areas from the system file, which ProDOS loads at ${}, to their places, but every order of the copies overwrites bytes of the file before they are copied (the area at {} first). Start the first program area at ${}, or place the areas further from ${}-${} |
| E0118 | write | The area at {} would overwrite the startup code that copies the areas into place, which runs at {} in the system file. Start the first program area at ${}, or leave {} out of the program areas |
| E0119 | check | Label '{}' is defined twice in this block. Rename one of them |
| E0120 | check | '{}' is a function, which runs on the 6502. Call it with 'jsr {}' |
| E0121 | check | Label '{}' is not defined in this asm block. Define it with '{}:' on a line of the block |
| E0122 | check | '{}' is passed in register {}; Use the register directly |
| E0123 | check | '{}' lives in register {}; Use the register directly |
| E0124 | check | Unknown member '.{}'; assembly only has .lo and .hi, and fields of struct variables. Use one of those |
| E0125 | check | In assembly, a field must belong to a struct variable (lda player.hp). Fields through a pointer or in an array of structs have no fixed address. Read them with an index register: ldy #offset(T.field) and lda (p),y |
| E0126 | check | .{} of a value that is already one byte. Remove one '.{}' |
| E0127 | check | In assembly, an address can only have a constant added or subtracted. Write e.g. name+1 or (name+1).hi |
| E0128 | check | Only numbers can be negated or inverted. Use a constant here, not an address |
| E0129 | check | An assembly operand must be a constant, or the name of a variable, function or .label. Declare a constant for a computed value |
| E0130 | check | Division by zero. Check the divisor |
| E0131 | check | Shift count must be 0 to 63. Use a count in that range |
| E0132 | check | Assembly operands can only use + - * / % & \| ^ << >>. Declare a constant for anything else |
| E0133 | check | Offset {} from an address is outside memory. Use a smaller offset |
| E0134 | check | '{}' needs an operand. Write one after it, e.g. {} #0 or {} name |
| E0135 | check | '{}' has no immediate mode (#). Remove '#' to use the address, or use another instruction |
| E0136 | check | #{} does not fit in a byte. Use a value from -128 to 255, or .lo and .hi of it |
| E0137 | check | An address has two bytes. Write #name.lo or #name.hi |
| E0138 | check | '{}' needs a label. Use one, as in '{} .loop' |
| E0139 | check | .lo and .hi give a byte value, not an address. Use it as an immediate: #name.lo |
| E0140 | check | Address {} is outside memory. Use an address from $0000 to $FFFF |
| E0141 | check | '{}' takes no operand. Remove it |
| E0142 | check | '{}' has no {} mode. Use another addressing mode or instruction |
| E0143 | check | '{}' has no (address) mode. Write (pointer),y to read through a pointer |
| E0144 | check | '{}' has no {} mode. Use another addressing mode or instruction |
| E0145 | check | {} needs a zero-page address ($00-$FF), not ${}. Use a variable in zero page |
| E0146 | check | {} needs a zero-page address, not a {}. Use a variable in zero page |
| E0147 | check | {} needs a pointer in zero page, but '{}' is data, not a pointer. Declare one, as in 'var p: ptr u8 = addr({})', and use (p),y |
| E0148 | check | {} needs a zero-page address, but '{}' is data, which is never in zero page. Use another addressing mode, or a variable in zero page |
| E0149 | check | {} needs a zero-page address, but '{}' is at ${}. Place it in zero page ('@ zp' or an address below $100) |
| E0150 | check | 'jsr' calls a subroutine, which can change {}, the register of the loop variable. Remove 'using {}' from the loop, or call a routine that keeps {} |
| E0151 | check | This changes {}, which holds the loop variable. Remove 'using {}' from the loop, or leave {} unchanged |
| E0152 | check | '{}' is an interrupt handler: it ends with rti, so jsr cannot call it. Install its address instead: lda #{}.lo |
| E0153 | check | '{}' is inline: it is copied into each Grousy caller and has no address of its own. Call it from Grousy, or remove 'inline' |
| E0154 | check | '{}' takes '{}' in memory, which assembly cannot set. Pass it in a register ({}: {} using A), or call {} from Grousy |
| E0155 | check | jmp (...) at ${} reads its high byte from ${} on the 6502, since the address ends in $FF. Move '{}' |
| E0156 | check | '{}' is data, which is read-only. Declare it with 'var' to change it |
| E0157 | check | Loop variable '{}' cannot be changed inside the loop. Use a 'while' loop to change the counter yourself |
| E0158 | check | '{}' is a bank area, so the import names the bank the module goes in. Write '@ {}[{}]', or another bank's number |
| E0159 | check | The bank's number must be known at compile time. Use a number or a constant |
| E0160 | check | Bank {} is the fixed bank when the image has {} banks, and it holds the resident program at {}. Use a bank from 0 to {} |
| E0161 | check | The board '{}' has at most {} banks, the last {} fixed, so a module goes in bank 0 to {}, not {}. Use a number in that range |
| E0162 | check | The vector '{}' names '{}', and {}. Select banks in main only |
| E0163 | check | The interrupt handler '{}' reaches '{}' ({}), and {}. Select banks in main only |
| E0164 | check | '{}' in an inline asm fn would end the function that calls it, since the code is copied there. Remove it: the code simply runs on after the copy |
| E0165 | check | '{}' can reach its end without returning a value. Add a 'return' at the end |
| E0166 | check | Only a function call can be used as a statement. Assign the value to a variable, or remove it |
| E0167 | check | 'break' and 'continue' must be inside a loop. Use 'return' to leave the function |
| E0168 | check | '{}' does not return a value. Remove the value, or give the function a return type |
| E0169 | check | '{}' must return a {} value. Write the value after 'return' |
| E0170 | check | '{}' in an asm fn has no initial value: the assembly sets it. Remove the value and store it in the assembly |
| E0171 | check | Local variable '{}' needs an initial value. Write one: var {}: {} = 0 |
| E0172 | check | A struct cannot have an initial value. Assign its fields |
| E0173 | check | An initial value for a local array is not supported yet. Assign the elements, or use a global or data |
| E0174 | check | Structs are never copied, so a struct cannot be assigned. Assign its fields one by one, or copy the memory with mem.copy |
| E0175 | check | The left side of an assignment must be a variable, an array element, a field, or .lo/.hi of one. Assign to one of those |
| E0176 | check | Whole arrays cannot be assigned. Assign the elements in a loop, or copy the memory with mem.copy |
| E0177 | check | '{}' does not work on pointers; only '+=' and '-=' do. Convert the pointer with 'as u16' for other operators |
| E0178 | check | '{}' needs a number on the left. Use a number variable, or '=' with the whole value |
| E0179 | check | Expected {}, found {}: '{}' is {}. Convert with 'as {}' |
| E0180 | check | Expected {}, found {}. Convert with 'as u16' |
| E0181 | check | {} does not fit in {} ({} to {}), the type of {}, which it is combined with. {} |
| E0182 | check | '{}' is data, which is read-only. Declare it with 'var' to change it |
| E0183 | check | Loop variable '{}' cannot be changed inside the loop. Use a 'while' loop to change the counter yourself |
| E0184 | check | '{}' is data, which is read-only. Declare it with 'var' to change it |
| E0185 | check | Loop bounds must be numbers. Use integer values, or convert with 'as' |
| E0186 | check | A loop from a negative bound counts with a signed variable, but the other bound is {}. Convert it with 'as {}' |
| E0187 | check | 'step' must be a non-zero constant, or a u8 variable in a loop that counts up with a u8 counter. Use one of those |
| E0188 | check | 'step' must be between -127 and 127. Use a smaller step, or a 'while' loop |
| E0189 | check | A step of {} goes the wrong way from {} to {}. Change the sign of the step, or swap the bounds |
| E0190 | check | A loop variable can only use X or Y. Write 'using X' or 'using Y' |
| E0191 | check | {} {} loop variable does not fit in {}. Remove 'using {}', or use bounds that fit in {} |
| E0192 | check | {} is already used by an enclosing loop. Use the other index register, or leave out 'using' |
| E0193 | check | The loop body calls '{}', which can change {}. Remove 'using {}', or call only routines that keep {}: a function that leaves {} alone can say so with 'keeps {}' |
| E0194 | check | A variable step must be a u8, but this is {}: a variable step cannot be negative. Use a constant negative step to count down |
| E0195 | check | A variable step must be a u8, but this is {}. Convert with 'as u8' if it always fits |
| E0196 | check | A variable step needs a u8 loop counter, but the bounds are {}. Use a constant step, or u8 bounds |
| E0197 | check | The loop reaches {}, past the end of '{}' (length {}). Make the loop stop before {} |
| E0198 | check | 'match' on a 16-bit value is not supported yet. Match on .lo or .hi, or use if / else if |
| E0199 | check | 'match' needs a u8 or i8 value, not {}. Convert it with 'as u8', or use if / else if |
| E0200 | check | This arm can never run: '_' above it matches every value. Put '_' last |
| E0201 | check | The range {}..={} is empty; Write the smaller value first |
| E0202 | check | {} is already matched at {}; each value may appear in one pattern only. Remove it from one of the patterns |
| E0203 | check | An 'indexed match' needs at least one pattern besides '_': its table covers the values from the lowest pattern to the highest. Add a pattern, or remove 'indexed' |
| E0204 | check | A match pattern must be a constant: a number, a character or a const. Use if / else if to compare with a variable |
| E0205 | check | A condition must be bool, not {}. Compare it, e.g. 'x != 0' |
| E0206 | compile-time | '{}' is a built-in function; Choose another name |
| E0207 | compile-time | A const fn's parameter is a name and a compile-time type. Write 'n: int' |
| E0208 | compile-time | A const fn runs at compile time, so '{}' is in no register. Remove 'using {}' |
| E0209 | compile-time | Parameter '{}' is declared twice. Rename one of them |
| E0210 | compile-time | A const fn runs at compile time, so its value is in no register. Remove 'using {}' |
| E0211 | compile-time | A const fn takes and returns arrays of any length. Write '_' for the length, e.g. '[int; _]' |
| E0212 | compile-time | '{}' is already declared at {}. Use another name |
| E0213 | compile-time | '{}' is already declared at {}. Use another name |
| E0214 | compile-time | A const fn's array holds compile-time values, stored nowhere. Remove 'linear' or 'indexed' |
| E0215 | compile-time | '{}' exists only at compile time, so it has no address. Remove the '@' |
| E0216 | compile-time | '{}' needs an initial value. Write 'var {} = ...' |
| E0217 | compile-time | Only a function call can be used as a statement. Assign the value to a variable, or remove it |
| E0218 | compile-time | A const fn's loop runs at compile time, with its variable in no register. Remove 'using {}' |
| E0219 | compile-time | 'break' and 'continue' must be inside a loop. Use 'return' to leave the function |
| E0220 | compile-time | '{}' returns no value. Remove the value, or give it a return type, e.g. 'const fn {}(...) -> int' |
| E0221 | compile-time | '{}' must return {} value. Write the value after 'return' |
| E0222 | compile-time | '{}' returns a value, so it cannot emit assembly: a generator returns nothing. Move the emit into a const fn with no return type |
| E0223 | compile-time | A generator is called as a statement of the const fn, not inside 'emit'. Move '{}(...)' out of the emit |
| E0224 | compile-time | A const fn runs at compile time, so it cannot run assembly. Use 'emit { ... }' to generate assembly where the const fn is called |
| E0225 | compile-time | This statement cannot run at compile time. Remove it from the const fn |
| E0226 | compile-time | {} is a real number, which exists only at compile time. Use a constant or a const fn to compute the value, e.g. 'const K = round({} * 40)' |
| E0227 | compile-time | A list built with 'for' is computed at compile time. Use a 'for' loop to fill the array at runtime |
| E0228 | compile-time | 'repeat' builds an array at compile time. Use a 'for' loop to fill the array at runtime |
| E0229 | compile-time | '{}' is a generator, which emits assembly. Call it on a line of its own in an asm block |
| E0230 | compile-time | '{}' is a const fn, which runs only at compile time. Use it in a constant, in data or in a global's initial value |
| E0231 | compile-time | {}() works only at compile time. Use it in a constant, in data, in a global's initial value or in a const fn |
| E0232 | compile-time | '{}' is a real number, which exists only at compile time. Use it in a constant or a const fn, e.g. 'const {}_40 = round({} * 40)' |
| E0233 | compile-time | This value exists only at compile time. Use it in a const, data or a const fn |
| E0234 | compile-time | '{}' is an array, which a const cannot hold. Use data, e.g. 'data {}: [u8; _] = ...' |
| E0235 | compile-time | '{}' is the real number {}, which has no runtime type. Remove the type to keep a real constant, or use round(x), floor(x), ceil(x) or trunc(x) |
| E0236 | compile-time | This value is the real number {}, but an int is expected here. Use round(x), floor(x), ceil(x) or trunc(x) to make it an int |
| E0237 | compile-time | This value is an array of {}, which only data or a global array can hold. Use it as their initial value, e.g. 'data t: [u8; _] = ...' |
| E0238 | compile-time | A label() value is only for emit in a generator. Use it in a const fn that emits assembly |
| E0239 | compile-time | This value is a label, an address decided when the program is placed, so a constant cannot hold it. Use addr() in the initial value of a var or data, or pass the label to a generator |
| E0240 | compile-time | This value is not an array. Use a list, a string or a const fn that returns an array |
| E0241 | compile-time | Expected {} values, found {}. Change the length to {}, or write '_' to take it from the value |
| E0242 | compile-time | A compile-time array holds numbers or bools, so it cannot fill a table of {}. Use a table of numbers |
| E0243 | compile-time | Element {} is {}, but the table holds bool. Use true and false |
| E0244 | compile-time | Element {} is the real number {}, which needs rounding to fit in {}. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0245 | compile-time | Element {} is {}, but the table holds {}. Use round() or floor() for a real number |
| E0246 | compile-time | Element {} is {}, which does not fit in {} ({} to {}). Use '& $FF' to keep the low byte, or a wider element type |
| E0247 | compile-time | '{}' is a function, not a value. Use addr({}) for its address |
| E0248 | compile-time | '{}' is a variable, which a const fn cannot read. Use a const or data |
| E0249 | compile-time | '{}' is a variable, whose value is not known at compile time. Use a const or data |
| E0250 | compile-time | '{}' is a const fn; Call it with () |
| E0251 | compile-time | '{}' is a function, not a value. Use addr({}) for its address |
| E0252 | compile-time | '{}' is a struct type, not a value. Use sizeof({}) for its size |
| E0253 | compile-time | '{}' runs on the 6502, so compile-time code cannot call it. Use a const fn |
| E0254 | compile-time | '{}' runs on the 6502, so compile-time code cannot call it. Use a const fn |
| E0255 | compile-time | '{}' is a {}, not a function. Remove the () |
| E0256 | compile-time | addr({}) is a label, decided when the program is placed, so it cannot be part of a constant. Use it in a generator's emit |
| E0257 | compile-time | '{}' is a constant, which has no address. Use the constant itself |
| E0258 | compile-time | '{}' is a {}, which has no address. Use addr() with a global, data or a function |
| E0259 | compile-time | This is a whole record, a {}, which is not a compile-time value. Read one field, as in table[i].field |
| E0260 | compile-time | '{}' holds addresses, which are decided after compile-time evaluation. Read a table without addr() |
| E0261 | compile-time | '{}' is read while its own initial value is computed, so it depends on itself. Give it a value that does not read '{}' |
| E0262 | check | Only the program's main file has 'fn main()'; '{}' is a module. Rename the function |
| E0264 | check | Only the program's main file may export functions; '{}' is a module. Move the 'export' line to the main file |
| E0268 | check | The {} '{}' has the name of {}, so '@ {}' would be ambiguous. Rename the {} |
| E0269 | check | '{}' is an overlay area, which holds one overlay at a time, loaded from disk; it has no banks. Remove '[...]' |
| E0270 | check | '{}' is a region, not an overlay area; '@' on an import names an area of the build's "overlays". Use the name of an overlay area |
| E0271 | check | The build's map has no overlay area '{}'. Add "overlays": { "{}": "first..=last" } to the build's "memory" |
| E0272 | check | A binary's jump table is at the start of its first program area, so its 'export' line has no address. Remove the '@' and the address, or add 'fn main()' for a program whose table plug-ins call |
| E0273 | check | 'main' must have no parameters and no return value. Remove them |
| E0274 | check | 'main' must have a body. Remove the address and write the body |
| E0275 | check | 'main' cannot be an interrupt handler; Give the handler another name |
| E0276 | check | 'main' cannot be inline: nothing calls it. Remove 'inline' |
| E0277 | check | A program with 'main' cannot export functions without an address. Give the table an address in ROM ('export f @ $E000'), or remove the 'export' line |
| E0278 | check | A program with 'main' cannot export functions without an address: 'export' alone builds a binary for another program to call, which has no 'main'. Give the table an address for plug-ins to call ('export f @ $0900'), or remove 'main' |
| E0279 | check | '{}' is not a function, so it cannot be exported. Remove it from the export line |
| E0280 | check | '{}' is not declared; 'export' names functions of the main file. Declare it there, or remove it from the export line |
| E0281 | check | 'setup' is the name of the binary's startup entry (entry 0 of the jump table). Rename the function |
| E0282 | check | 'main' is where the program starts; plug-ins cannot call it. Remove it from the export line |
| E0283 | check | '{}' is exported twice. Remove one |
| E0284 | check | '{}' is an interrupt handler, which the CPU calls through a vector; it cannot be an entry of the jump table. Export a plain function that does the work |
| E0285 | check | '{}' is inline: it has no code of its own to put in the jump table. Remove 'inline' |
| E0286 | check | '{}' is a routine at a fixed address, not part of this binary. Remove it from the export line |
| E0287 | check | '{}' takes '{}' in memory, which {} cannot set. Pass it in a register ({}: {} using A) |
| E0288 | check | The address of the export table must be known at compile time. Use a constant, such as $0900 |
| E0289 | check | The export table ({} bytes) at ${} does not fit in memory. Use a lower address |
| E0290 | check | {} has no 'setup' routine. The host calls setup first, at entry 0 of the jump table. Declare 'fn setup() @ ${}' in {} |
| E0291 | check | '{}.setup' is at ${}, but setup is entry 0 of the jump table, at the start of the binary's first program area (${}). Move setup to ${} in {}, or start the first program area at ${} |
| E0292 | check | '{}.setup' must take nothing and return nothing: it is the binary's startup code. Remove its parameters and return value |
| E0293 | check | 'setup' is the name of the binary's startup entry (entry 0 of the jump table). Rename the function |
| E0294 | check | '{}.{}' at ${} overlaps the entry before it: each entry of the jump table is a 3-byte jmp, from ${}. Move it to ${} or later |
| E0295 | check | '{}.{}' at ${} is outside the binary's first program area {}, where the jump table is. Move it in {} to the table, after the entry before it |
| E0296 | check | '{}.{}' has fixed inputs, which a function of the binary cannot receive. Declare them as parameters in registers |
| E0297 | check | '{}' is this binary's data '{}'. Use '{}' |
| E0298 | check | '{}' is this module's data '{}'. Use '{}' |
| E0299 | check | The build's map depends on itself: a constant it uses needs a variable placed in one of its regions. Give that constant a value that does not use the variable |
| E0300 | check | A memory range must be known at compile time. Use numbers and constants |
| E0301 | check | '{}' is the name of an imported module; Choose another name |
| E0302 | check | '{}' is already declared at {}. Rename one of them |
| E0303 | check | '{}' depends on itself: {}. Give one of them a value that does not use the others |
| E0304 | check | '{}' is a module; Use the names in it as {}.name |
| E0305 | check | '{}' is not declared. Check the spelling, or declare it |
| E0306 | check | '{}' is a field, not a function; only functions can be called. Remove the () |
| E0307 | check | '{}' is not a function: '{}' is a {}, not a module. Check the spelling of the module name |
| E0308 | check | '{}' is private to the module {}; only code in {} can use it. Remove 'private' there, or use another of its functions |
| E0309 | check | '{}' cannot be used in a declaration of {}: {} and {} import each other, and {} is declared after {}. Move {} to {}, or to a module both import |
| E0310 | check | '{}' is not declared. Check the spelling, or declare it in {} |
| E0311 | check | '{}' is tile data in the chr area '{}', in the PPU's memory, which the CPU cannot read. Use addr({}) for its PPU address, or len({}) |
| E0312 | check | '{}' belongs to {}, which is {} as {}. They are never loaded together and share their memory. Keep shared state in a resident module or the main file |
| E0313 | check | The main file has no module header; 'module' is only for modules that have parameters. Remove the header |
| E0314 | check | The module header says '{}' but the file is {}.grousy; the name must match the file. Rename one of them |
| E0315 | check | Module '{}' has no parameters (it has no 'module {}(...)' header). Remove the arguments from the import |
| E0316 | check | Module '{}' has no parameter '{}'; its parameters are {}. Use one of those names |
| E0317 | check | Parameter '{}' is set twice. Remove one |
| E0318 | check | A module parameter is an integer type or bool. Use u8, i8, u16, i16 or bool |
| E0319 | check | '{}' cannot be used in a parameter value, since it does not check without the rest of the program: {}. Write the value as a number |
| E0320 | check | '{}' is not a constant that a parameter value can use: a parameter value uses literals and the main file's constants that do not depend on imported modules. Write the value as a number, or check the spelling |
| E0321 | check | The value of parameter '{}' is not known at compile time. Use numbers and constants |
| E0322 | compile-time | An assert condition is a bool. Write a comparison, e.g. COUNT <= 64 |
| E0323 | compile-time | An assert condition must be known at compile time. Use constants, sizeof and len |
| E0324 | compile-time | {the assert's text} (assert at {}) |
| E0325 | check | A constant cannot be a struct. Declare it as data: 'data {} = {} { ... }' |
| E0326 | check | The value of '{}' is not known at compile time. Use numbers and constants, or a var for a value computed at run time |
| E0327 | check | Constants must be numbers or bool. Use data for an array or a string |
| E0328 | check | '{}' is a built-in function; Choose another name |
| E0329 | check | Fixed inputs are only for routines at a fixed address. An asm fn sets up its inputs in its own code. Remove it |
| E0330 | check | Fixed inputs are only for routines at a fixed address (fn name(...) @ $addr). Give the parameter a name and a type: 'name: type' |
| E0331 | check | A struct cannot be passed to a function, since structs are never copied. Pass a pointer (ptr {}) or an index |
| E0332 | check | Parameters must be numbers or bool. Pass a pointer to an array: ptr u8 |
| E0333 | check | Parameter '{}' is declared twice. Rename one of them |
| E0334 | check | Register {} is used by more than one parameter. Use another register for one of them |
| E0335 | check | Parameter '{}' of an inline asm fn must be passed in a register (using A, X, Y, AX, AY or XY): it is copied into each caller, which has no memory for it. Add 'using A', 'using X' or 'using Y' |
| E0336 | check | Parameter '{}' must be passed in a register (using A, X, Y, AX, AY or XY): a routine at a fixed address has no memory for parameters. Add 'using A', 'using X' or 'using Y' |
| E0337 | check | A function cannot return a struct, since structs are never copied. Return a pointer (ptr {}) or an index |
| E0338 | check | Functions can only return numbers or bool. Return a pointer to an array: ptr u8 |
| E0339 | check | Only an asm fn, an inline asm fn or a routine at a fixed address can return a bool using overflow: no instruction sets the V flag, so a fn cannot 'return true' in it. Return it using carry, zero or negative |
| E0340 | check | 'using' needs a return type. Write it before 'using': -> u8 using A |
| E0341 | check | A fixed input must be a constant. Use a number, true, false or a const |
| E0342 | check | The carry takes true or false. Write 'true using carry' or 'false using carry' |
| E0343 | check | A fixed input goes in A, X, Y or the carry, not {}. Use one of those |
| E0344 | check | The carry is set more than once. Remove one |
| E0345 | check | Register {} is used by more than one parameter. Use another register for one of them |
| E0346 | check | The address must be known at compile time. Use a number or a constant |
| E0347 | check | Address ${} is outside memory. Use an address from $0000 to $FFFF |
| E0348 | check | 'keeps' lists the registers A, X and Y, not {}. Flags always count as changed. Remove {} |
| E0349 | check | {} is listed twice after 'keeps'. Remove one |
| E0350 | check | '{}' returns a value in {}, so it cannot keep {}. Remove {} from 'keeps' |
| E0351 | check | A {} value cannot be passed using {}. Use {} |
| E0352 | check | '{}' is a long byte array ({} bytes), which is zeroed at startup and has no initial value. Fill it at run time, or declare it with 'data' |
| E0353 | check | '{}' is noinit, so it cannot have an initial value. Leave out one or the other |
| E0354 | check | '{}' is at a fixed address, which is never zeroed; Leave out 'noinit' |
| E0355 | check | Data must be an array, a string or a struct, unless it is placed with '@'. Use 'const' for a single value |
| E0356 | check | A variable at a fixed address cannot have an initial value. Assign it at the start of main, or use data |
| E0357 | check | A variable in a region cannot have an initial value: the region is not part of the program file. Assign it at the start of main |
| E0358 | check | This value is a [u8; {}] array, but '{}' is {}. Change the type to [u8; {}] |
| E0359 | check | Expected {} bytes, found {}. Change the length to {}, or write '_' to take it from the value |
| E0360 | check | A string must have at least one character. Write at least one |
| E0361 | check | '{}' has no code in the {} encoding. Write the byte as \$NN |
| E0362 | check | include_bytes() takes a file name in quotes. Write include_bytes("file.bin") |
| E0363 | check | Cannot read '{}' ({}): {}. Check the file name, relative to the source file |
| E0364 | check | '{}' is empty. Use a file with at least one byte |
| E0365 | check | 'indexed' is for arrays of structs, e.g. 'indexed var list: [Enemy; 20]'. Arrays of numbers are indexed directly. Remove 'indexed' |
| E0366 | check | An indexed array is at most 256 bytes, so that every byte is reachable with an 8-bit offset; '{}' is {} ({} records of {}). Use fewer records, or step through it with a pointer |
| E0367 | check | 'linear' is for arrays of 16-bit values or structs, e.g. 'linear var pts: [u16; 32]' or 'linear var list: [Enemy; 8]'. Remove 'linear' |
| E0368 | check | 'linear' is only for arrays of 16-bit values or structs: the elements of a {} are one byte each, so they are already stored in order. Remove 'linear' |
| E0369 | check | A linear array of 16-bit values has at most 128 elements, so that the doubled index fits in a register; '{}' has {}. Leave out 'linear' to store it split |
| E0370 | check | '{}' needs a type or an initial value. Write one: var {}: u8 |
| E0371 | check | Data arrays need a written type. Write data {}: [u8; _] = [...], where '_' takes the length from the list |
| E0372 | check | Array variables need a written type. Write var {}: [u8; _] = [...], where '_' takes the length from the list |
| E0373 | check | An array must be initialized with [ ... ]. Write the elements in brackets |
| E0374 | check | Expected {} values, found {}. Change the length to {}, or write '_' to take it from the list |
| E0375 | check | A global's initial value must be known at compile time. Assign it at the start of main instead |
| E0376 | check | Expected {}, found a {} literal. Use a struct literal only for a struct |
| E0377 | check | {} is {}, an address, not a {}. Declare the record as data and write '{}' |
| E0378 | check | A {} is initialized with a struct literal. Write '{} { {} = ... }' |
| E0379 | check | '{}' is not a struct, so '{} { ... }' is not a struct literal. Check the spelling of the struct name |
| E0380 | check | This is a {} literal, but the value here is a {}. Write '{} { ... }' |
| E0381 | check | '_' is padding, which has no value; fields not listed are 0. Remove '_ = ...' |
| E0382 | check | '{}' has no field '{}'. Use one of its fields: {} |
| E0383 | check | '{}' is given twice in this {} literal. Remove one |
| E0384 | check | A string is a [u8; {}] array, but the field '{}' is {}. Change the field to [u8; {}] |
| E0385 | check | The field '{}' is {}: expected {} bytes, found {}. Write a string of {} characters |
| E0386 | check | The field '{}' is {}: expected {} values, found an array of {}. Return an array of {} values |
| E0387 | check | The field '{}' is {}, so its value is a list or an array from a const fn. Write [ ... ] with {} values |
| E0388 | check | The field '{}' is {}: expected {} values, found {}. Write {} values |
| E0389 | check | A struct literal is only the initial value of a global or of data: structs are never copied, so here it would be stores at run time. Assign the fields one by one, e.g. '{}' |
| E0390 | check | '.{}' of an address is one byte, a u8, but this value is {}. Use a [u8; n] table, or the whole address |
| E0391 | check | An address in an initial value is filled in when the program is placed, so it can only be used alone, plus or minus a constant, or as .lo / .hi. Assign other values at the start of main |
| E0392 | check | '{}' is in {}, which is {} as {}. They are never loaded together, so the address would point at the wrong memory. Take the address in resident code, or put one of them in another area |
| E0393 | check | 'ptr' needs the type it points to. Write e.g. 'ptr u8' |
| E0394 | check | Unknown type '{}'. Check the spelling, or declare a struct of that name |
| E0395 | check | '{}' is not a type. Use a number type, bool, ptr, an array or a struct |
| E0396 | check | A pointer must point to a number, bool, pointer or struct. Use the array's element type: ptr u8 |
| E0397 | check | Array elements must be numbers, bool, pointers or structs. Use one array per row, or a longer array |
| E0398 | check | The length '_' is taken from a list or string initial value, include_bytes(), a list built with 'for' or a const fn's array, so it works only on a global var or data with one, as in 'data t: [u8; _] = [1, 2, 3]'. Write the length here |
| E0399 | check | Array length must be known at compile time. Use a number or a constant |
| E0400 | check | An array of {} has at most 256 elements. Only a global var or data of u8 or i8 may be longer (spec 3.2), and it is used through a pointer. Split it into arrays of at most 256 |
| E0401 | check | Array length must be 1 to 256, not {}. Use a length in that range |
| E0402 | check | An array of {} has at most 65536 elements, all of memory, not {}. Use a smaller length |
| E0403 | check | '{}' is a built-in encoding, so the prefix {}"..." would have two meanings. Rename the encoding |
| E0404 | check | 'default encoding' sets the encoding of the whole program's text, so it goes in the main file; '{}' is a module. Move the line to the main file, or write the prefix on each literal ({}"...") |
| E0405 | check | The program has one 'default encoding' line, at line {}. Remove one |
| E0406 | platform | The {} has no default encoding: its text is tile numbers, which each game chooses (spec 2.1). Write a 'default encoding' line in the main file, or write an encoding's prefix before the quote |
| E0407 | check | '{}' is private to the module {}; only code in {} can use it. Remove 'private' there |
| E0408 | check | Unknown encoding '{}': the module {} declares no encodings. Check the module name, or declare it in {} |
| E0409 | check | '{}' is a {}, not an encoding. Use an encoding's name before the quote |
| E0410 | check | The 'ascii' encoding is not supported yet. Use one of: {}, or declare an encoding |
| E0411 | check | Unknown encoding '{}'. Use one of: {} |
| E0412 | check | The byte of {} in the encoding '{}' uses '{}' itself. Write the byte as a number |
| E0413 | check | The byte of {} in the encoding '{}' uses the encoding '{}', which needs '{}'. Write the byte as a number |
| E0414 | check | The encoding '{}' is based on itself, through '{}'. Change the base of one of them, or remove it |
| E0415 | check | An encoding's byte must be known at compile time. Use a number or a constant |
| E0416 | check | {} is not a byte; an encoding gives each character one byte, $00 to $FF. Use a value in that range |
| E0417 | check | The range {} has {} characters, but an encoding has 256 bytes. Split the range |
| E0418 | check | The range {} has {} characters, so from ${} its bytes pass $FF. Start it at ${} or lower, or split the range |
| E0419 | check | {} is listed twice in the encoding '{}', also at line {}. Remove one |
| E0420 | check | The byte of {} in the encoding '{}' uses a character without a prefix, which is in the default encoding '{}', and that needs this byte. Write the byte as a number, or write a prefix before the quote |
| E0421 | check | A string can only be the value of data or a global array. Declare it as data, e.g. 'data HI = "HI"', and pass addr(HI), len(HI) |
| E0422 | check | An array literal can only be used to initialize a global array. Declare the list as data, and read it from there |
| E0423 | check | '{}' is a const fn; Call it with () |
| E0424 | check | '{}' is a function; Call it with () |
| E0425 | check | '{}' is a struct type, not a value. Use sizeof({}) for its size, or a variable of the type |
| E0426 | check | A pointer to a struct cannot be indexed: p[i] would need a multiply by the struct size. Move the pointer instead: p = p + sizeof({}) |
| E0427 | check | Index {} is too large: p[i] reaches 256 bytes, which is 128 {} values. Move the pointer forward first: p + 256 |
| E0428 | check | Only arrays and pointers can be indexed. Use .lo or .hi for a byte of a 16-bit value |
| E0429 | check | '{}' has {} elements, too many for a u8 index. Read it through a pointer: addr({}) |
| E0430 | check | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0431 | check | Unknown member '.{}'. Use .lo or .hi, or a field of a struct |
| E0432 | check | .{} needs a number; Convert the pointer first: (p as u16).{} |
| E0433 | check | .{} needs a 16-bit value, not {}. Remove '.{}': a {} is one byte already |
| E0434 | check | Cannot convert to {}. Convert to a number, bool or pointer type |
| E0435 | check | Numbers cannot be converted to bool; Compare instead, e.g. 'x != 0' |
| E0436 | check | Cannot convert {} to {}; only u16 and pointers convert to a pointer. Convert to u16 first |
| E0437 | check | Cannot convert {} to {}; a pointer converts only to u16 or another pointer. Convert to u16 first, then take .lo or .hi |
| E0438 | check | Cannot convert {} to {}. Convert one element or field of it instead |
| E0439 | check | '!' needs a bool; Use '~' to flip bits |
| E0440 | check | Unary '{}' needs a number. Use '!' to negate a bool |
| E0441 | check | '~' needs a number; Use '!' for bool |
| E0442 | check | A struct is not a number; Use one of its fields, e.g. s.x {} 1 |
| E0443 | check | '{}' needs bool values; Use '{}' for bits |
| E0444 | check | Structs cannot be compared; Compare their fields, e.g. a.x == b.x |
| E0445 | check | Cannot compare {} with {}; Convert one side with 'as' |
| E0446 | check | bool values can only be compared with == and !=. Use one of those |
| E0447 | check | Only numbers can be shifted. Convert the value to a number with 'as' |
| E0448 | check | '{}' only works on constants. Use a library function at run time (mul8, div8, ...), or shifts for powers of two |
| E0449 | check | Division by zero. Check the divisor |
| E0450 | check | '{}' needs numbers. Use '&&', '\|\|' and '!' for bool values |
| E0451 | check | '{}' does not work on pointers. Convert to u16 first: (p as u16) |
| E0452 | check | Two pointers cannot be added. Convert them to u16 first: (p as u16) |
| E0453 | check | Cannot subtract {} from {}; Convert one side with 'as' |
| E0454 | check | A pointer cannot be subtracted from a number. Convert the pointer with 'as u16' |
| E0455 | check | A number before a pointer is not pointer arithmetic. Write '{} + {}' to move the pointer, or convert the pointer with 'as u16' for a number |
| E0456 | check | A pointer moves by an unsigned number; Use '-' to move back |
| E0457 | check | A pointer moves by a u8 or u16, not {}. Convert the offset with 'as u16' |
| E0458 | check | The shift count must be a constant. Use shl8/shr8 for a variable count |
| E0459 | check | Shift count must be 0 to {}. Use a count in that range |
| E0460 | check | addr({}) is in {}, which is {} as {}. They are never loaded together, so the address would point at the wrong code. Take the address in resident code, or put one of them in another area |
| E0461 | check | '{}' is inline: it is copied into each caller and has no address of its own. Remove 'inline' |
| E0462 | check | '{}' takes '{}' in memory, which a call through an address cannot set. Pass it in a register ({}: {} using A) |
| E0463 | check | '{}' is reached through a pointer, so it has no fixed address. addr() works on fields of struct variables. Add the field's offset to the pointer: p + offset(T.field) |
| E0464 | check | '{}' is in an array of structs, which is stored as one table per field, so the record has no address. addr() works on fields of struct variables. Declare the array 'linear' to keep each record in one piece |
| E0465 | check | '{}' has a variable index, so its address is not known at compile time. Use a constant index, or add the record's offset to the array's address |
| E0466 | check | len() takes one array. Write len(name) |
| E0467 | check | len() needs an array. Use sizeof() for the size of a type |
| E0468 | check | len() needs an array. Use sizeof() for the size of a type |
| E0469 | check | include_bytes() can only be the value of data or a global array. Declare data with it: data name = include_bytes("file.bin") |
| E0470 | check | addr() takes the name of a variable, array or data, a field of a struct variable, or an element with a constant index. Write addr(name) |
| E0471 | check | addr({}) is known only when the program is placed, so it cannot be part of a constant. Use it in a var, data or code |
| E0472 | check | '{}' is a constant, which has no address. Use data for a value in memory |
| E0473 | check | '{}' lives in a register and has no address. Remove 'using' to keep it in memory |
| E0474 | check | '{}' is stored as one table per field, so there is no record to point to. Declare it 'linear var' to store whole records |
| E0475 | check | sizeof() takes one type name. Write e.g. sizeof(Enemy) |
| E0476 | check | '{}' is not a function. Check the spelling, or declare it |
| E0477 | check | '{}' is not a function. Remove the () |
| E0478 | check | '{}' is an interrupt fn, which only the CPU or another interrupt fn calls. Install its address in the interrupt vector, or call it from an interrupt fn |
| E0479 | check | '{}' takes {} argument(s), not {}. Pass {}: {}({}) |
| E0480 | check | '{}' takes '{}' in {}, which holds the loop variable. Remove 'using {}' from the loop |
| E0481 | check | '{}' takes a fixed input in {}, which holds the loop variable. Remove 'using {}' from the loop |
| E0482 | check | '{}' calls the inline function '{}', which is copied into it and uses '{}', {} of {}. {} and {} are {}, never loaded together, and share their memory. Keep shared state in a resident module or the main file |
| E0483 | check | '{}' calls the inline function '{}', which is copied into it and takes addr({}). {} and {} are {}, never loaded together, so the address would point at the wrong code. Take the address in resident code |
| E0484 | check | '{}' calls the inline function '{}', which is copied into it and calls '{}'. {} and {} are {}, so they are never loaded together. Call between them from resident code |
| E0485 | check | '{}' calls '{}', but the modules {} and {} are {}, and only one bank is selected at a time. Put both modules in the same bank, or call between them from resident code |
| E0486 | check | '{}' calls '{}', but the modules {} and {} are both in the overlay area '{}', so they are never loaded together. Call between them from resident code, or put one of them in another area |
| E0487 | check | 'implements' puts a jump table in an overlay's file, but '{}' is not placed in an overlay area. Place it with 'import {} @ area implements {}'; a resident program offers entries with 'export f, g @ address' |
| E0488 | check | '{}' is named twice after 'implements'. Remove one |
| E0489 | check | '{}' is not a module the main file imports; 'implements' names interface modules. Add 'import {}' to the main file |
| E0490 | check | '{}' is placed in the overlay area '{}'; an interface must be resident. Remove '@ {}' from its import |
| E0491 | check | {} and {} both implement {} in bank {} of the bank area '{}', so their tables would be on the same bytes. Put them in different banks |
| E0492 | check | The tables of {} and {} overlap in {}: '{}.{}' at {} and an entry of {} at {}. Move the routines of one interface so that each one's 3-byte jmp has its own addresses |
| E0493 | check | '{}.{}' has no function in {}. Write 'fn {}({}){}' in {} |
| E0494 | check | '{}' does not match '{}.{}': it is 'fn {}({}){}', the interface says 'fn {}({}){}'. Change the function to match |
| E0495 | check | '{}.{}' is data {} provides. Declare '{} = ...' in {} |
| E0496 | check | '{}' does not match '{}.{}'. Declare it as '{} = ...' |
| E0497 | check | '{}' has no routines at a fixed address to implement. Remove it from the 'implements' list, or declare its entries as 'fn name() @ address' |
| E0498 | check | '{}.{}' at ${} overlaps the entry before it: each entry of the table is a 3-byte jmp. Move it to ${} or later in {} |
| E0499 | check | '{}.{}' at ${} is outside the overlay area '{}' {}, where {}'s jmp to it would go. Move the routine into the area in {} |
| E0500 | check | '{}.{}' has fixed inputs, which a function of {} cannot receive. Declare them as parameters in registers |
| E0501 | check | '{}.{}' at {} is outside the overlay area '{}' {}, so {} cannot provide it. Move the variable into the area in {}, or remove 'volatile' if it is not data of the overlay |
| E0502 | check | Only global variables and data can be aligned: a local's memory is shared with other functions' (spec 8.1). Move the variable out of the function |
| E0503 | check | The alignment must be known at compile time. Use a number or a constant, as in '@ align(256)' |
| E0504 | check | The alignment must be a power of two from 2 to 32768, not {}. Use one such as 64, 256 or 2048 |
| E0505 | check | Only global variables can have a fixed address. Move the variable out of the function |
| E0506 | check | '{}' is a {} of the main file and a {} of this module (line {}), so '@ {}' would be ambiguous. Rename the {} |
| E0507 | check | '{}' is a variable, but the chr area '{}' is ROM the PPU reads, so it holds only tile data. Declare it with 'data' |
| E0508 | check | The offset must be known at compile time. Use a number or a constant |
| E0509 | check | '{}' ({} bytes) at offset ${} does not fit in '{}' ({}, {} bytes). Use an offset up to ${} |
| E0510 | check | The address must be known at compile time. Use a number or a constant |
| E0511 | check | Address ${} is outside memory. Use an address up to $FFFF, less the variable's size |
| E0512 | check | '{}' is a built-in type; Choose another name |
| E0513 | check | Struct '{}' contains itself, so its size would be endless. Use a pointer: ptr {} |
| E0514 | check | Struct '{}' has no fields. Add at least one field |
| E0515 | check | Field '{}' is declared twice in '{}' (first at {}). Rename one of them |
| E0516 | check | A field that is an array of structs is not supported yet. Use an array of structs outside the struct, or a pointer |
| E0517 | check | A field offset must be known at compile time. Use a number or a constant |
| E0518 | check | Field offset {} is outside memory. Use an offset from 0 to $FFFF |
| E0519 | check | Field '{}' (offset {}, {} byte(s)) overlaps field '{}' (offset {}, {} byte(s)). Move one with '@ offset' |
| E0520 | check | Struct '{}' is {} bytes, more than memory. Make its fields smaller |
| E0521 | check | '_' is padding in struct '{}': it takes space but has no name, so it cannot be read or written. Give the field a name to use it |
| E0522 | check | Struct '{}' has no field '{}'. Use one of its fields: {} |
| E0523 | check | '{}' is at offset {} of the struct; through a pointer, (p),y reaches offsets 0 to 255. Move the pointer to the field first: p + offset(T.field) |
| E0524 | check | An array field in an array of structs needs a constant index, since a variable one would need a multiply. Declare the array 'linear' and step through it with a pointer |
| E0525 | check | An array field in an array of structs needs a constant index, since the record's offset is already in the index register. Use a pointer to step through the array |
| E0526 | check | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0527 | check | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0528 | check | '{}' reaches offset {} of the struct; through a pointer, (p),y reaches offsets 0 to 255. Move the pointer to the field first: p + offset(T.field) |
| E0529 | check | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0530 | check | '{}' is {} bytes, more than the 256 an 8-bit offset reaches, so it cannot be indexed with a variable. Use a pointer to step through it: p = p + sizeof({}) |
| E0531 | check | '{}' has records of {} bytes, and a variable index into a linear array needs 1, 2, 4 or 8. Add '_' fields to {} to make it {} bytes (e.g. _: [u8; {}]), or declare the array 'indexed var {}' to use a table of {} bytes |
| E0532 | check | offset() takes a struct type and one of its fields. Write e.g. offset(Enemy.hp) |
| E0533 | check | '{}' is not a struct type. Use offset() with a struct type and one of its fields, e.g. offset(Enemy.hp) |
| E0534 | check | '{}' is not a struct, so it has no field '{}'. Remove '.{}' |
| E0535 | check | Struct '{}' has no field '{}'. Use one of its fields: {} |
| E0536 | check | {} does not fit in 16 bits. Use a value from -32768 to 65535 |
| E0537 | check | Cannot combine {} and {}. Convert one side with 'as' |
| E0538 | check | Cannot mix signed and unsigned ({} and {}); Convert one side with 'as' |
| E0539 | check | This function call does not return a value. Call it as a statement on its own |
| E0540 | check | A struct cannot be used as a value, since structs are never copied. Use one of its fields, or a pointer: addr(...) gives a ptr {} |
| E0541 | check | Expected bool, found a number. Write true or false, or compare, as in 'x != 0' |
| E0542 | check | Expected {}, found a number. Use a {} here |
| E0543 | check | '~' gives {} here, a pattern wider than {}: the value before '~' has bits above {}. Use a value that fits in {} before '~' |
| E0544 | check | {} does not fit in {} ({} to {}). Use a value in that range, or a wider type |
| E0545 | check | Expected {}, found {}. Convert with 'as {}' |
| E0546 | check | Expected {}, found {}. Convert with 'as u16' first, then 'as {}' |
| E0547 | check | Expected {}, found {}. Convert with 'as u16' first, then take .lo or .hi |
| E0548 | check | Expected {}, found {}. Convert with 'as u16' first, then 'as {}' |
| E0549 | check | Expected {}, found {}. Convert with 'as {}' |
| E0550 | check | Expected bool, found {}. Compare instead, as in 'x != 0' |
| E0551 | check | Expected {}, found bool. Write 1 for true, 0 for false |
| E0552 | check | Expected {}, found bool. Convert with '{}' (0 or 1), or use 'if' to choose another number |
| E0553 | check | Expected {}, found {}: '{}' is a whole array, which is never a value. Use one element, as in {}[0], or addr({}) for its address |
| E0554 | check | Expected {}, found {}, a whole array, which is never a value. Use one element of it, or its address with addr() |
| E0555 | check | Expected {}, found {}, which does not convert to {}. Use a {} here |
| E0556 | check | {}. Declare '{}' as a pointer: 'const {}: {} = ${}' |
| E0557 | check | This constant expression goes outside the signed 64-bit range of constant arithmetic (-9223372036854775808 to 9223372036854775807). Use smaller values |
| E0558 | check | '{}' is called by another interrupt fn (so it is compiled as a part, ending with rts) and its address is also used to install it (which needs rti). Use it one way, or write a second interrupt fn for the other |
| E0559 | check | '{}' has {}, so it can only be called as a part of another interrupt fn. An interrupt handler takes no parameters and returns no value: the CPU calls it, not your code. Remove them, or call it only from an interrupt fn |
| E0560 | check | '{}' (called from {}) and '{}' (called from {}) both use '{}', a private variable of its module. An interrupt could change it while the other is using it. Call functions of this module from only main or only one interrupt handler |
| E0561 | check | Recursion is not allowed: {}. Use a loop instead, with an array as the stack if needed |
| E0562 | platform | The {} has no cartridges. Remove the build's "cartridge" |
| E0564 | platform | The {} has no board '{}'. Use one of: {} |
| E0565 | platform | The board '{}' has no option '{}'. Remove the build's "options" |
| E0566 | platform | The build chooses one {}, and its options name {}. Remove '{}' |
| E0567 | check | The range ${}..=${} is outside memory ($0000-$FFFF). Use addresses in that range |
| E0568 | check | The range starts at ${} and ends at ${}, before its start. Write the lower address first |
| E0569 | platform | A '{}' area is part of a cartridge board, which the {}. Remove the range |
| E0570 | check | No program area is left: the reserved ranges cover all of the board '{}'s ROM for the program, {}. Leave room for the program |
| E0571 | check | No program area is left: the reserved and region ranges cover all of ${}-${}. Leave room for the program |
| E0572 | check | No RAM is left for variables: the build's ranges cover all of {}. Leave room for the variables |
| E0573 | platform | The board '{}' has no banks. Remove the range, or name a board with banks, such as "uxrom" |
| E0574 | platform | The board '{}' switches banks at {}, not at {}. Write '${}..=${} bank {}' |
| E0575 | platform | The board '{}' has one bank area at {}, and the map already declares it as '{}'. Remove the range |
| E0576 | check | The area '{}' is declared twice. Give each area its own name |
| E0577 | platform | The board '{}' {}. {} |
| E0578 | platform | A chr area lies in the PPU's pattern tables, $0000-$1FFF; {} does not. Use addresses in that range |
| E0579 | platform | The board '{}' has one CHR ROM, and the map already declares it as '{}'. Remove the range, or join the two |
| E0580 | check | The area '{}' is declared twice. Give each area its own name |
| E0581 | platform | A "program" range has no meaning on the {}: the board '{}' gives the code areas ({}), and the variables are in RAM, {}{}. Remove the range, or use "reserved" or "regions" to take a range out of ROM or RAM |
| E0582 | check | A region must lie in RAM, {}; {} does not. Use addresses in one of them |
| E0583 | check | A region must lie in RAM, {}; {} does not ({} repeats the RAM, and the board '{}' has no RAM elsewhere). Use addresses in that range |
| E0584 | check | A reserved range must lie in RAM, {}, or in the board's ROM, {}; {} does not. Use addresses in one of them |
| E0585 | check | A zeropage range must lie in $00-$FF; {} does not. Use addresses below $100 |
| E0586 | check | The region '{}' is declared twice. Give each region its own name |
| E0587 | check | The overlay area '{}' is declared twice. Give each area its own name |
| E0588 | check | {} ({}) overlaps {} ({}, line {}). Ranges may not overlap, except volatile ones. Move one of them |
| E0589 | platform | This file is in the folder for the {} platform ({}); this program is compiled for {}. Use --target {} for it, or a main file outside {}/ |
| E0590 | check | Only the program's main file places modules in overlay areas, since the areas belong to the whole program. Import '{}' plainly here and write 'import {} @ {}' in the main file |
| E0591 | check | Only the program's main file can set the parameters of '{}', since a module is loaded once. Import it plainly here and set {} in the main file |
| E0592 | check | '{}' is this file, the program's main file, which cannot be imported. Remove this import |
| E0593 | check | '{}' is the program's main file, which cannot be imported. Move what {} needs from it into a module that both import |
| E0594 | check | The module file is named {}; Write 'import {}' |
| E0595 | check | '{}' is both a library module ({}) and your file {}. Rename your file, e.g. to my_{}, and import it by its new name |
| E0596 | platform | '{}' is a module for the {} platform; this program is compiled for {}. Remove the import, or use a module for {} |
| E0597 | platform | '{}' is a module for the {} platform ({}); this program is compiled for {}. Add {}/{}, or remove the import |
| E0598 | check | Cannot find module '{}': there is no {} in the library ({}) or in {}. Check the spelling, or put {} next to the importing file |
| E0599 | syntax | A character literal holds exactly one character; Use "..." for a string |
| E0600 | syntax | Unterminated block comment. Add '*/' where the comment ends |
| E0601 | syntax | Grousy has no '0x'. Write hex numbers with '$', as in ${} |
| E0602 | syntax | The real number {} is too large. Use a value below 1.7e308 |
| E0603 | syntax | Number has no digits. Write digits after '$' or '0b', e.g. $FF or 0b1010 |
| E0604 | syntax | Invalid digit '{}' in number {}. Use 0-9 in a decimal number, 0-9 and A-F after '$', 0 and 1 after '0b' |
| E0605 | syntax | Number is too large. Use a value up to $7FFFFFFFFFFFFFFF (9223372036854775807) |
| E0606 | syntax | Grousy has no '{}{}'. Write '{} {} 1' |
| E0607 | syntax | Grousy has no '{}{}'. Write '{} 1' instead |
| E0608 | syntax | Unexpected character '{}'. Remove it, or put it in a string or a comment |
| E0609 | syntax | String is not closed with '"'. Add '"' at its end, on the same line |
| E0610 | syntax | Character literal is not closed with '''. Add ''' after the character |
| E0611 | syntax | The character U+{} has no code in any encoding. Write the byte it stands for as \$NN |
| E0612 | syntax | Unknown escape '\{}'. Use \0, \n, \\, \", \' or \$NN for a byte |
| E0613 | syntax | This is nested more than {} deep (brackets, operators in a row, blocks or types). Split it with a constant, a variable or a function |
| E0614 | syntax | Expected {}, found '{}', which is a keyword. Use another name |
| E0615 | syntax | Expected {}, found {} |
| E0616 | syntax | A line cannot start with '{}': the line break before it ends the expression. Move '{}' to the end of the line before, where the expression then continues |
| E0617 | syntax | Expected end of statement, found {}. Put each statement on its own line, or separate them with ';' |
| E0618 | syntax | '{}' is imported twice. Remove one of the imports |
| E0619 | syntax | 'private' goes before a declaration (const, var, data, struct or fn); found {}. Write it at the start of the declaration it hides |
| E0621 | syntax | 'module' must be the first line of the file, before the imports. Move it there |
| E0623 | syntax | 'inline' goes before 'fn', e.g. 'inline fn wait_frame() { ... }'; found {}. Write 'inline fn' or remove 'inline' |
| E0624 | syntax | An inline function needs a body; '@ $addr' declares a routine that is already there. Remove 'inline' or the address |
| E0625 | syntax | An interrupt handler in assembly is an 'asm fn' that saves what it changes and ends with rti; 'interrupt' is for handlers in Grousy. Remove 'interrupt' |
| E0626 | syntax | 'interrupt' goes before 'fn', e.g. 'interrupt fn raster() { ... }'; found {}. Write 'interrupt fn' or remove 'interrupt' |
| E0627 | syntax | An interrupt handler needs a body; '@ $addr' declares a routine that is already there. Remove 'interrupt' or the address |
| E0628 | syntax | An asm block must be inside a function. Use 'asm fn name() { ... }' for a whole function in assembly |
| E0629 | syntax | Expected 'const', 'var', 'data', 'struct' or 'fn', found {}. Check that statements are inside a function, and that each '{' has its '}' |
| E0630 | syntax | 'noinit' goes before 'var', e.g. 'noinit var buffer: [u8; 256]'; found {}. Write 'noinit var' or remove 'noinit' |
| E0631 | syntax | 'volatile' goes before 'var', e.g. 'volatile var flags: u8 @ $C000'; found {}. Write 'volatile var' or remove 'volatile' |
| E0632 | syntax | 'noinit' is for variables; data is never zeroed. Remove 'noinit' |
| E0633 | syntax | 'noinit' is written twice. Remove one |
| E0634 | syntax | 'volatile' is for variables; data is read-only, so nothing changes it. Remove 'volatile' |
| E0635 | syntax | 'volatile' is written twice. Remove one |
| E0636 | syntax | 'export' lists functions declared elsewhere, so it is not followed by 'fn'. Remove 'fn' here and declare the function on its own: 'export {}' and 'fn {}() { }' |
| E0637 | syntax | A program has one export table. Write all its functions on the 'export' line with the '@' |
| E0643 | syntax | Struct '{}' is not closed with '}'. Add '}' after its last field |
| E0644 | syntax | A struct field's '@' is its offset from the start of the struct, so it cannot be aligned. Write the offset, as in '@ 2' |
| E0645 | syntax | Expected ',' or a line break after the field, found {}. Separate the fields with ',' or a line break |
| E0646 | syntax | Encoding '{}' is not closed with '}'. Add '}' after its last line |
| E0647 | syntax | A range of characters includes its last one. Write '..=', as in 'a'..='z' |
| E0648 | syntax | The range '{}'..='{}' goes down. Write the lower character first: '{}'..='{}' |
| E0649 | syntax | Expected ',' or a line break after the byte, found {}. Separate the lines with ',' or a line break |
| E0650 | syntax | An encoding lists characters, not bytes of another encoding. Remove '{}' before the quote |
| E0651 | syntax | '\0' and '\$NN' are bytes, not characters, so an encoding has no code to give them. Write a character, such as 'A' or '\n' |
| E0652 | syntax | 'indexed' replaces 'linear': it stores records the same way. Write 'indexed var', not 'indexed linear var' |
| E0653 | syntax | 'indexed' is for arrays of structs, which cannot be data. Write 'indexed var list: [Enemy; 8]' |
| E0654 | syntax | 'indexed' replaces 'linear': it stores records the same way. Write 'indexed var', not 'linear indexed var' |
| E0655 | syntax | 'linear' goes before 'var' or 'data', e.g. 'linear var list: [Enemy; 8]'; found {}. Write 'linear var' or remove 'linear' |
| E0656 | syntax | Data is read-only and lives in the program; '@ zp' is for variables. Remove '@ zp', or make it a var |
| E0657 | syntax | '@' takes one location (an address, a region, 'zp' or 'align(n)'), and this has two. Remove 'align(n)', or the other location |
| E0658 | syntax | A const fn runs at compile time and has no address. Remove '@' and the address, and give it a body |
| E0659 | syntax | A const fn runs at compile time, so it has no registers to keep. Remove 'keeps' |
| E0660 | syntax | '{}' is a 6502 instruction, so an asm line cannot call a generator of that name. Use another name |
| E0661 | syntax | Expected a parameter 'name: type', or a fixed input such as 'true using carry'; found {}. Write the parameter as 'name: type' |
| E0662 | syntax | For a routine at a fixed address, 'keeps' comes after the address. Write fn {}(...) @ $addr keeps {} |
| E0663 | syntax | An asm fn at a fixed address is not supported yet. Remove 'asm' and the body to declare a routine that is already there, or remove the address |
| E0664 | syntax | A function with a body at a fixed address is not supported yet. Without a body, it declares a routine that is already there. Remove the address or the body |
| E0665 | syntax | Unknown register or flag '{}'. Use A, X, Y, AX, AY, XY, carry, zero, negative or overflow |
| E0666 | syntax | The struct literal '{} {' is not closed with '}'. Add '}' after its last field |
| E0667 | syntax | A struct literal gives a field its value with '=', since ':' means "has type". Write '{} = ...' |
| E0668 | syntax | Expected ',' or '}' after the value of '{}', found {}. Separate the fields with ',' or a line break |
| E0669 | syntax | Comparisons cannot be chained; Use '&&' |
| E0670 | syntax | Expected '..' or '..=', found {}. Write a range as first..last, or first..=last to include the last value |
| E0671 | syntax | A list built with 'for' has one 'for'. Write a const fn with nested loops for more |
| E0672 | syntax | A list built with 'for' has no filter. Write a const fn with a loop and an 'if' for that |
| E0673 | syntax | '[{}; {}]' is not an array in Grousy, where [T; n] is only an array type. Write repeat({}, {}) |
| E0674 | syntax | Grousy has no '*' to read through a pointer. Write '{}[0]' for the value {} points to |
| E0675 | syntax | '%' does not start a binary number. Write binary numbers as 0b{} |
| E0676 | syntax | Expected an expression, found {} |
| E0677 | syntax | Block is not closed with '}'. Add '}' where it ends |
| E0678 | syntax | 'const fn' must be declared outside functions. Move it to the top level of the file |
| E0679 | syntax | 'emit' adds assembly to the caller only in a const fn, a code generator. Write the assembly in an 'asm { }' block here, or move it into a const fn |
| E0680 | syntax | '{} {' starts a struct literal, which is a value, not a statement. Write 'asm { ... }' for assembly, or use the literal as a variable's initial value |
| E0681 | syntax | 'data' must be declared outside functions. Move it to the top level of the file |
| E0682 | syntax | A struct must be declared outside functions. Move it to the top level of the file |
| E0683 | syntax | 'private' is only for top-level declarations; names inside a function are always private to it. Remove 'private' |
| E0684 | syntax | 'data' must be declared outside functions. Move it to the top level of the file |
| E0685 | syntax | 'asm fn' must be declared outside functions. Move it to the top level of the file |
| E0686 | syntax | 'interrupt fn' must be declared outside functions. Move it to the top level of the file |
| E0687 | syntax | An assert is checked at compile time. Write it at the top level or in a const fn |
| E0688 | syntax | 'module' must be the first line of the file, outside functions. Move it there |
| E0689 | syntax | 'noinit' is for global variables; local variables are never zeroed. Remove 'noinit' |
| E0690 | syntax | 'volatile' is for global variables; nothing else can change a local variable. Remove 'volatile' |
| E0691 | syntax | 'inline fn' must be declared outside functions. Move it to the top level of the file |
| E0692 | syntax | 'match' is not closed with '}'. Add '}' after its last arm |
| E0693 | syntax | '_' matches every value, so it must be alone in its arm. Write '_ => ...' on its own |
| E0694 | syntax | A range in a match includes its end. Write 'low..=high' |
| E0695 | syntax | Expected a statement or '{ }' after '=>'. Write what the arm does, or '{ }' to do nothing |
| E0696 | syntax | Expected '..' or '..=', found {}. Write a range as first..last, or first..=last to include the last value |
| E0697 | syntax | asm block is not closed with '}'. Add '}' after its last line |
| E0698 | syntax | 'var' lines go at the start of an asm fn, before the first instruction. Move this line up |
| E0699 | syntax | 'var' is not allowed inside an asm block. Declare the variable before the block, or use 'var' lines at the start of an asm fn |
| E0700 | syntax | Labels in assembly start with '.'. Write .{}: |
| E0701 | syntax | Unknown instruction '{}'. Use a 6502 mnemonic such as lda, sta or jmp, or write a label as .name: |
| E0702 | syntax | Expected the end of the line after the instruction, found {}. Put each instruction on its own line |
| E0703 | syntax | ';' is not used in assembly. Write one instruction per line, and comments with // |
| E0704 | syntax | An immediate operand is one byte, and an address has two. Write #name.lo or #name.hi |
| E0705 | syntax | Expected x or y after ',', found '{}'. Write ',x' or ',y' |
| E0706 | syntax | Expected {} in {}, found '{}'. Write {} |
| E0707 | compile-time | {the assert's text} |
| E0708 | compile-time | This label() is used but never placed (generated by the call at {}). Place it in an emit with its variable's name and ':', e.g. 'emit { top: }' |
| E0709 | check | '{}' counts up, so it never runs. {} |
| E0710 | layout | Branch to {} is out of range ({} bytes; a branch reaches -128 to 127). Use jmp |
| E0711 | layout | The address {} is {}${}, outside memory. Use a smaller offset |
| E0712 | layout | '{}' at {} overlaps the {} at {}, which must be at the start of the first program area. Give the export table an address after ${} |
| E0713 | layout | The overlay '{}' needs {} bytes of code, data and variables, plus {} bytes of fixed data, but its area {} has {}: {}. Make the area larger, or leave one of the modules out of it |
| E0714 | layout | The variables need {} bytes, but the RAM for variables, {} ({} bytes), has room for {}. Make arrays smaller, use 'data' for tables that never change (they stay in ROM), or put small variables in zero page with '@ zp' |
| E0715 | layout | A program with 'main' starts at ${}, where the {} {} goes, but its first program area begins at ${}. Start the build's first "program" range at ${} |
| E0716 | layout | '{}.setup' promises to keep {}, but the binary's startup code changes it. Remove {} from its 'keeps' list |
| E0717 | layout | '{}' changes {}, which '{}' promises to keep. Change the function so that it leaves {} alone, or remove {} from the routine's 'keeps' list |
| E0718 | layout | '{}' at {} is outside the {} area {} ({}), where its module is loaded. Fixed data of an overlay module must lie in its own area; Put data for the resident program in the main file or a resident module |
| E0719 | platform | The {} vector (${}) must be the address of an interrupt fn or an asm fn, which return with rti. Declare it 'interrupt fn {}' |
| E0720 | platform | '{}' selects banks on the board '{}', but the build names no board. Remove the import, or give the build "cartridge": { "board": "{}", ... } |
| E0721 | check | The program has no 'fn main()'. Add 'fn main() { }' |
| E0722 | platform | A {} program is a cartridge that starts in 'main', so it cannot be a binary without one. Add 'fn main()', and remove the 'export' line |
| E0723 | check | 'export {}' builds a binary that plugs into {}'s jump table, which a program with 'main' does not. Write the program's own functions instead: 'export f, g @ address', or remove 'main' |
| E0724 | check | 'export {}' takes the entries and their addresses from {}, so the export line names nothing else. Remove the second '{}' |
| E0725 | check | {} does not fit in {} ({} to {}), the type of the constant '{}' in it, which sets the operation's type. Use a smaller value |
| E0726 | check | {} does not fit in {} ({} to {}), the type of '{}', which it is combined with. Use a smaller value |
| E0727 | platform | The board '{}' has no default {}, so the build's options name one: {}. Write {} |
| E0728 | platform | A cartridge has no disk to load an overlay from. Remove the range, and place modules in banks: "banks": { "{}": "${}..=${}" } and 'import m @ {}[0]' |
| E0729 | platform | A {} program is a cartridge image, so its build in grousy.json names the board. Add {} to the build ({}) |
| E0730 | syntax | Expected ',' or ']' after this element, found {}. Write ']' to end the list |
| E0731 | syntax | '{}' (U+{}) cannot be in a name: names use A-Z, a-z, 0-9 and '_'. Write the name with these |
| E0732 | check | '{}' is not declared. Add 'import {}' at the top of the file to use the module {} |
| E0733 | command | grousy run has no model of the {}. Use an emulator to run the program |
| E0734 | command | {} {} |
| E0735 | command | '{}' is not an address and a byte. Write them as $DC00=$FF |
| E0736 | command | '{}': '{}' is not {}. Write $DC00=$FF or 56320=255 |
| E0737 | command | A binary without main cannot be run on its own. Call it from a program that loads it, and run that program |
| E0738 | command | '{}' is not a variable or an address. Write one, as in score, main.count, $C000-$C0FF or $C000:16 |
| E0739 | command | '{}' shows no bytes. Give a byte count of 1 or more |
| E0740 | command | '{}' ends before it starts. Write the lower address first |
| E0741 | command | '{}' goes past $FFFF. Give a range that ends at $FFFF or below |
| E0742 | command | '{}' is tile data in a chr area, at ${} in the PPU's memory, and --dump shows the CPU's memory. Check tile data in an emulator |
| E0743 | command | '{}' goes past $FFFF ('{}' is at ${}). Give a smaller byte count |
| E0744 | command | '{}': '{}' is not an address or count. Write $C000 or 49152 |
| E0745 | command | '{}' is not a variable of the program. Check the spelling: did you mean {}? |
| E0746 | command | The function '{}' has no code of its own (an inline function is copied into each caller, and a function nothing calls is left out). Measure a function that calls it |
| E0747 | command | There is no function '{}' in the program. {} |
| E0748 | command | A binary without main cannot be run on its own. Measure the function in a program that loads and calls it |
| E0749 | command | --no-warnings and --warnings-as-errors cannot be given together. Remove one of them |
| E0750 | command | --target is given more than once. Give one target |
| E0751 | command | No target given. Write {} |
| E0752 | command | Unknown target '{}'. Use {} |
| E0753 | command | Unknown option {}. Check the spelling |
| E0754 | command | {} is a second source file, and {} takes one. Remove it |
| E0755 | command | {} is an option of {}, not of {}. Remove it |
| E0756 | command | {} has no value. Give a whole number above 0 after it |
| E0757 | command | {} has no value. Give its value after it |
| E0758 | command | {} needs a whole number above 0, found '{}'. Give a number of 1 or more, in digits |
| E0759 | command | {} needs a whole number from 1 to {}, found '{}'. Give a number in that range, in digits |
| E0760 | command | Internal error ({}): {}. Report it with the program that caused it |
| E0761 | command | Cannot read {}: it is a folder. Give a .grousy file |
| E0762 | command | Cannot read {}: {}. Check the path |
| E0763 | command | -o {} is a folder. Give a file name in it, as in -o {} |
| E0764 | command | Cannot write {}: the folder {} does not exist. Create it, or give -o a path in a folder that exists |
| E0765 | command | {} would overwrite the source file {}. Give -o another name |
| E0766 | command | Two outputs would be written to {}. Give -o another name |
| E0767 | command | Cannot write {}: {} |
| E0768 | command | No source file given. Name a .grousy file |
| E0769 | command | No variant given. Name .grousy files, or give --code |
| E0770 | project | {} is empty. Write {} |
| E0771 | project | {} goes on after its object. Remove what follows the closing '}' |
| E0772 | project | {} is not valid JSON: {}. Check the JSON at this place: a missing comma, colon, quote or bracket |
| E0773 | project | The field '{}' is given twice in this object. Remove one of them |
| E0774 | syntax | The range is empty. Write first..=last, as in "$C000..=$CFFF" |
| E0775 | syntax | A memory range includes its last address, so it is written with '..='. Write first..=last |
| E0776 | syntax | The range goes on after its last address, at {}. Remove what follows the last address |
| E0777 | project | 'memory' is {}, and it must be an object from each kind of memory to its ranges. Write it as { "program": [ "$0801..=$9FFF" ] } |
| E0778 | project | '{}' is a kind only a platform's own map has. Use {} |
| E0779 | project | The memory map has no kind '{}'. Use {} |
| E0780 | project | '{}' is {}, and it must be an object from each name to its range. Write it as { "name": "$C000..=$CFFF" } |
| E0781 | project | '{}' is not a name a program can write after '@'. Use letters, digits and '_', starting with a letter or '_' |
| E0782 | project | '{}' is {}, and it must be a list of ranges. Write it as [ "$C000..=$CFFF" ] |
| E0783 | project | A range is a string, "first..=last", and this is {}. Write it in quotes, as in "$C000..=$CFFF" |
| E0784 | project | The project file holds {}, and it must hold an object. Write an object with 'builds' |
| E0785 | project | A project file has no field '{}'. Use '$schema', 'description', 'default', 'platforms', 'target', 'main', 'variants', 'output', 'warnings' or 'builds' |
| E0786 | project | The project file has no 'builds'. Add 'builds', an object from each build's name to its target and main file |
| E0787 | project | 'default' names the build '{}', which the project does not have. Use one of: {} |
| E0788 | project | The '$schema' address does not end in the format's version, as in 'project-{}.json'. Write the address of the project format's schema, which ends in 'project-{}.json' |
| E0789 | project | The project file is version {} of the format, and this compiler reads version {}. Use a compiler that reads version {}, or write the file in version {} |
| E0790 | project | 'builds' is {}, and it must be an object from each build's name to the build. Write it as { "c64": { "target": "c64", "main": "main.grousy" } } |
| E0791 | project | 'builds' is empty. Add a build, as in "c64": { "target": "c64", "main": "main.grousy" } |
| E0792 | project | '{}' is not a build name. Use letters, digits, '-' and '_' |
| E0793 | project | The build '{}' is {}, and it must be an object. Write it as { "target": "c64", "main": "main.grousy" } |
| E0794 | project | Unknown target '{}'. Use {} |
| E0795 | project | A build has no field '{}'. Use 'target', 'main', 'variants', 'memory', 'cartridge', 'startup', 'output', 'warnings' or 'description' |
| E0796 | project | The build '{}' has no 'target', and the project gives none at the top. Add "target" to the build or to the top of the project: one of {} |
| E0797 | project | The build '{}' has no 'main', and the project gives none at the top. Add "main" to the build or to the top of the project: the program's main file, relative to the project file |
| E0798 | platform | A {} program is a cartridge image, so the build names its board. Add {} ({}) |
| E0799 | project | The main file '{}' does not exist ({}). Give the main file's path relative to the project file's folder |
| E0800 | platform | The {} has no variant '{}'. Use one of: {} |
| E0801 | project | 'output' is the name of the build's files, without a folder or an extension, and '{}' is not. Write a name such as "game_cart" |
| E0802 | project | 'cartridge' is {}, and it must be an object. Write it as { "board": "uxrom", "options": [ "vertical" ] } |
| E0803 | project | 'options' is {}, and it must be a list of the board's options. Write it as [ "vertical" ] |
| E0804 | project | 'cartridge' has no field '{}'. Use 'board' or 'options' |
| E0805 | project | 'cartridge' has no 'board'. Add "board": the name of the cartridge's board |
| E0806 | project | 'warnings' is '{}'. Use "report", "off" or "errors" |
| E0807 | project | '{}' is one line, and this one has a line break. Write it on one line |
| E0808 | project | {} is {}, and it must be a string. Write it in quotes |
| E0811 | command | -o names one program's file, and a project names its builds' files. Give the build an "output" in the project file |
| E0813 | command | The project has no build '{}'. Use one of: {} |
| E0814 | command | The project has no build{} for the {}. Use one of: {} |
| E0815 | command | grousy run builds one program, and more than one build is named. Name one build after the project file |
| E0816 | command | The project has {} builds and no 'default'. Name one after the project file: {} |
| E0817 | command | {} is the main file of {} in {}, and none is for the {}. Use one of: {}, or add a build for the {} |
| E0818 | command | {} is the main file of {} builds in {}: {}. Name one: grousy {} <build> |
| E0819 | project | The build is {}, and it must be an object. Write it as { "memory": { ... } } |
| E0820 | project | A build given with its source has no field '{}'. Use 'memory', 'cartridge' or 'startup' |
| E0821 | syntax | The memory map is given in the project file now, not in a memory block. {} |
| E0822 | syntax | The target is given in the project file now, not with 'default target'. {} |
| E0823 | project | {} has a comma after its last field or item, and JSON allows none there. Remove the comma |
| E0824 | command | The builds '{}' and '{}' would write the same interface module, {}.grousy, next to their main file {}. Give the binary a main file for each target |
| E0825 | project | The builds '{}' and '{}' differ only in case, and would share one folder on Windows and macOS. Rename one of them |
| E0826 | project | platform.json holds {}, and it must hold an object. Write an object with the platform's fields |
| E0827 | project | platform.json has no field '{}'. Use {} |
| E0828 | project | platform.json has no '{}'. Add "{}", which every platform gives |
| E0829 | project | '{}' is {}, and it must be true or false. Write true or false |
| E0830 | project | '{}' is an address, a string of one number from 0 to $FFFF, and this is {}. Write it as "$0801" or "2049" |
| E0831 | project | A range in platform.json is a string of two addresses, "first..=last", and this is {}. Write it as "$C000..=$CFFF" or "49152..=53247" |
| E0832 | project | Unknown {} '{}'. Use {} |
| E0833 | project | '{}' is not a platform name. Use a lowercase letter, then lowercase letters, digits, '_' and '-' |
| E0834 | project | A platform's map has no kind '{}'. Use {} |
| E0835 | project | '$schema' names {}, and this compiler reads version {}. Write "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/platform-{}.json" |
| E0837 | project | A byte is a string of one number from 0 to 255, and this is {}. Write it as "$0B", "11" or "0b1011" |
| E0838 | project | The map has neither 'program' nor 'ram': the compiler has nowhere to put the variables. Add "program": [ "first..=last" ], from the load address |
| E0839 | project | The header has no field '{}'. Use 'name' or 'bytes' |
| E0840 | project | '{}' has no field '{}'. Use 'writer' or 'extension' |
| E0841 | project | '{}' has no field '{}'. Use {} |
| E0842 | project | '{}' names its writer and its extension. Write "{}": { "writer": "prg", "extension": ".prg" } |
| E0843 | project | The platform is named '{}', and its package's folder '{}'. Write "name": "{}", or rename the folder |
| E0844 | project | 'program' is one range that starts at the load address, ${}. Write "program": [ "${}..=last" ] |
| E0845 | project | The range "{}" ends before it starts. Write the lower address first |
| E0846 | project | '{}' is {}, and it must be {}. Write {} there |
| E0847 | project | A label format holds {}, and it must hold an object. Write an object with 'extension' and 'line' |
| E0848 | project | A label format has no field '{}'. Use 'extension', 'files', 'header', 'line', 'places' or 'replace' |
| E0849 | project | '{}' is {}, and it must be {}. Write {} there |
| E0850 | project | A label format gives its 'line', and its 'extension' or its 'files'. Add "extension": ".lbl" and "line": "{addr:X4} {name}" |
| E0851 | project | '{}' has {}, which is not one of its fields. Use {}, with :X4 or :x4 for hex digits |
| E0852 | project | 'platforms' is {}, and it must be a list of package folders. Write it as [ "vendor/f256" ] |
| E0853 | project | The package folder '{}' has no platform.json ({}). Give the package's folder, relative to the project file's |
| E0854 | project | The package in '{}' is named '{}', a platform that ships with Grousy. Rename the package, and give its platform.json "name" the folder's new name |
| E0855 | command | grousy platform takes 'list', 'install <folder or .zip>', 'uninstall <name>' or 'verify [name]'. Write grousy platform list to see the installed platforms |
| E0856 | command | '{}' holds no platform.json. Name a platform package: a folder or a .zip with platform.json |
| E0857 | command | '{}' is a platform that ships with Grousy. Rename the package: a changed copy of a built-in platform is a package of its own name |
| E0858 | command | The package {} has errors in its modules, so it was not installed. Change the modules so that they check, then install the package again |
| E0859 | command | '{}' ships with Grousy, and cannot be uninstalled. Remove only packages that grousy platform list shows as installed |
| E0860 | command | No platform '{}' is installed. Write grousy platform list to see the installed platforms |
| E0861 | command | The {} has no label format '{}'. Use {} |
| E0862 | project | A list of bytes in '{}' goes at an address, and "{}" is a range. Write "${}" for the list, or one byte for the range |
| E0863 | project | A place in '{}' is an address or a range, and this is "{}". Write it as "$0400" or "$0400..=$07E7" |
| E0865 | project | The characters from screen code {} go past $FF: {} from ${}. Remove the last {} |
| E0866 | project | 'run.screen' gives the screen's address (or a pointer to it), its columns and its rows. Add "address", "columns" and "rows" |
| E0867 | project | 'run.screen.rowAddresses' has {} addresses, and the screen {} rows. Write an address for each row |
| E0868 | project | '{}' is a whole number from {} to {}, and this is {}. Write a number from {} to {} |
| E0869 | project | 'run.console' prints to the text screen, and 'run' has no 'screen'. Add "screen" to 'run' |
| E0870 | project | 'run.console' gives code ${} twice. Remove one of them |
| E0871 | project | 'run.console.window' gives its right edge twice, as 'right' and as 'width'. Remove one of them |
| E0872 | project | 'run.console' gives the cursor's bytes and the blank screen code. Add "cursor" and "blank" |
| E0873 | project | The screen codes for "{}" go past $FF: {} from ${}. Write a lower first screen code, or a shorter range |
| E0874 | project | '{}' needs '{}'. Add "{}" |
| E0875 | project | The routine '{}' at ${} prints to the text console, and 'run' has no 'console'. Add "console" to 'run' |
| E0876 | project | {} Replace the plug-in with one built for this compiler that uses only {} |
| E0877 | project | Unknown {} '{}'. Use {} |
| E0878 | project | Unknown {}.routine '{}'. Use {} |
| E0879 | project | 'plugin' names a DLL in the package's folder, and '{}' is not a DLL's file name. Write the file's name alone, such as "vic20.dll" |
| E0881 | project | Unknown {} '{}'. Remove 'run.devices', or name the plug-in that provides it in 'plugin' |
| E0882 | project | '{}' is not a board name. Use a lowercase letter, then lowercase letters, digits, '_' and '-' |
| E0883 | project | The board '{}' has no 'rom' and no 'program': the compiler has nowhere to put the program. Add "rom": [ "first..=last" ], the ROM the program fills |
| E0884 | project | '{}' has no field '{}'. Use {} |
| E0885 | project | '{}.banks' gives the bank window and the most banks an image may have. Add "area" and "max" |
| E0886 | project | '{}.eachBank' gives bytes at the end of every bank, and the board has no 'banks'. Remove "eachBank", or add "banks" |
| E0887 | project | The board has two options named '{}', and a build names an option alone. Rename one of them |
| E0888 | project | '{}.required' names the group '{}', which the board's options do not have. Remove it, or add the group to "options" |
| E0889 | project | '{}.file' names a writer and its extension together, or neither for the platform's. Add the one that is missing |
| E0890 | project | A build's map has no kind '{}'. Use {} |
| E0891 | project | A fix is a sentence that starts with a verb such as Use, Remove or Write, and "{}" does not. Start the fix with one of the verbs of the guide's chapter on platform packages |
| E0892 | project | Each entry of '{}' names a map kind or an import, with the reason and the fix its message gives. Write { "kind": "chr", "reason": "...", "fix": "..." } |
| E0893 | platform | The board '{}' {}. {} |
| E0894 | project | '{}.eachBank' gives how many bytes at the end of every bank the compiler fills. Add "last": 16, or the board's count |
| E0895 | project | A variant cannot change '{}'. Use 'title', 'base', 'parameters' or a field of the description but {} |
| E0896 | project | '{}' is the group '{}''s first variant, the default variant, which is the description as written and changes nothing. Remove its fields but 'title', or put a variant with no changes first |
| E0897 | project | The variants '{}' and '{}' both change '{}', and a build may choose both, from the groups '{}' and '{}'. Move the field into one group, or make the two variants change different fields |
| E0898 | project | The package has no module '{}' ({}){}. Use a module of the package, a .grousy file beside platform.json{} |
| E0899 | project | The module '{}' has no parameter '{}'. Declare it in the module's header, 'module {}({}: u8 = ...)' |
| E0900 | project | '{}' is {}, and a module parameter's value is a whole number or true or false. Write a number such as 65, or true or false |
| E0901 | check | '{}.{}' is set by the build's variant '{}', so an import cannot set it. Remove the argument, or name another variant in the build's "variants" |
| E0902 | platform | The variants '{}' and '{}' are both of the group '{}', and a build names one variant of each group. Remove '{}' or '{}' |
| E0903 | project | Two variants are named '{}', and a build names a variant alone. Rename one of them |
| E0904 | project | 'variants' is {}, and it must be a list of the target's variants. Write it as [ "8k", "ntsc" ] |
| E0905 | platform | The {} has no variants, so a build names none. Remove "variants" |
| E0906 | project | The package '{}' extends itself. Remove "extends", or name the platform whose library this package adds to |
| E0907 | project | The package {} extends '{}', which is not installed. Install {} first, then {} |
| E0908 | project | The package {} extends '{}', which leads back to {} through the packages it extends. Remove "extends" from one of them |
| E0909 | command | The installed package {} extends '{}', so {} stays installed while {} is. Remove {} first, with grousy platform uninstall {} |
| E0910 | project | The package {} extends '{}', which is neither installed nor one of the project's packages. Install {}, or add its folder to "platforms" |
| E0911 | platform | The startup file {} has no 'asm fn reset()' with no parameters: the compiler places it first, where the machine starts. Write asm fn reset() { ... jmp build.setup } |
| E0912 | check | 'build.{}' is a name the layout decides, which only a startup file and a per-bank file may use. Use it in the build's startup file, or name something of the program |
| E0913 | check | 'build.{}' is not a build name: they are {}. Use one of them |
| E0914 | check | A per-bank file is copied to the end of every bank, and 'build.{}' could point into the wrong bank: a per-bank file names only build.start. Use it, or move the code to the startup file |
| E0915 | check | A per-bank file is copied to the end of every bank, so it names only its own functions and labels, and '{}' is not the file's. Use build.start, or a function of this file |
| E0916 | layout | 'build.move_areas' has no value: a {} build moves no areas into place. Remove the call |
| E0917 | platform | The board '{}' points the interrupt vectors the program does not set to '{}', and the startup file has no function '{}'. Write asm fn {}() { rti } in the startup file |
| E0918 | project | The startup file '{}' does not exist ({}). Give the startup file's path relative to the project file's folder |
| E0919 | project | '{}' names a source file in the package's folder, and '{}' is not a .grousy file's name. Write the file's name alone, such as "startup.grousy" |
| E0920 | project | '{}.vectors' names the function a vector the program does not set points to. Add "default": "rti", a function of the startup file |
| E0922 | check | The build's {} file {} does not exist. Write the file, or correct the name that gives it |
| E0923 | project | platform.json has no 'file' and no 'boards', so a program has no file to be written to. Add "file", the program file's writer and extension, or boards that name theirs |
| E0924 | project | The board '{}' names no writer, and the platform has no 'file' of its own. Add "file": { "writer": ..., "extension": ... } to the board '{}' |
| E0925 | platform | The board '{}' requires the {} vector (${}), and no data sets it. Write data {}_vector: u16 @ ${} = addr({}), with your function |
| E0926 | project | '{}.run' is one of two forms: a write to a range selects the bank written, under a mask, or an access to a range selects the bank its offset gives. Write { "write": "first..=last", "mask": "$0F" } or { "access": "first..=last" } |
| E0927 | project | '{}.run' selects banks, and the board has no 'banks' to show them in. Add "banks", or remove "run" |
| E0928 | project | Unknown bank model '{}' in '{}'. Use a data form, { "write": ..., "mask": ... } or { "access": ... }, or name the plug-in that provides the model in 'plugin' |
| E0929 | check | Bank {} of '{}' ({}) and bank {} of '{}' ({}) are the same part of the board's ROM: a bank starts at its number times its window's size. Use another bank for one of them |
| E0930 | project | Two bank windows of '{}.banks' overlap: {} and {}. Give each window its own addresses |
| E0931 | project | '{}.eachBank' gives bytes at the end of every bank, and the board has {} bank windows: which of their banks the CPU could start in is not known. Remove "eachBank", or use one window |
| E0932 | project | '{}' is not a vector of the CPU. Use {} |
| E0933 | project | '{}.banks' lists no bank window. Add { "area": "first..=last", "max": 16 }, or remove "banks" |
| E0934 | project | '{}.{}' lists no range: the compiler has nowhere to put the program. Add "first..=last", the {} |
| E0935 | layout | '{}' at {} is in the bank window {}, and its module is in the board's fixed ROM. Place it in {}, or put its module in a bank with 'import m @ area[n]' |
| E0936 | command | '{}' is not a .zip file, or it is damaged. Name a platform package: a folder or a .zip with platform.json |
| E0937 | command | Cannot install '{}': {}. Check the path, and that no other program has the package's files open |
| E0938 | command | {} is the main file of {} builds for the {} in {}: {}. Write the variant in a file that is the main file of one build, or of none |
| E0939 | command | Cannot uninstall '{}': {}. Check that no other program has the package's files open |
| E0940 | check | The build's {} '{}' sets '{}' to {}, which its type {} cannot hold. Declare it as '{}: {}' |
| E0941 | project | The variant '{}' has the base '{}', and the group '{}' has no variant '{}'. Use one of: {} |
| E0942 | project | The variant '{}' of the group '{}' has the base '{}', a variant of the group '{}'. Name a variant of the group '{}', or remove "base" |
| E0943 | project | The variant '{}' has itself as its base. Name another variant of the group, or remove "base" |
| E0944 | command | '{}' ships with Grousy, and verify checks installed packages. Name a package that grousy platform list shows as installed |
| E0945 | project | The variant '{}' has no title. Give it a "title" that says what it is, such as "8 KB expansion"; a base's is not taken |
| E0946 | project | The parameter '{}' of the module '{}' is {} ({}), and {} does not fit. Write a value that fits, or give the parameter another type in the module's header |
| E0947 | syntax | '.{}' places bytes, so it is not a label name. Use another name |
| E0948 | syntax | '{}' needs a value. Write one or more after it, separated by commas: {} 1, 2 |
| E0949 | syntax | A bytes line takes its values without '#'. Remove '#' |
| E0950 | syntax | A bytes line takes no strings. Declare the text as 'data', or write a character for each byte ('a', 'b') |
| E0951 | check | {} does not fit in a byte. Use a value from -128 to 255, .lo and .hi of it, or .word |
| E0952 | check | An address has two bytes, and .byte places one. Write name.lo or name.hi, or use .word |
| E0953 | check | {} does not fit in a word. Use a value from -32768 to 65535 |
| E0954 | check | .lo and .hi give one byte of an address, and .word places two. Remove it, or use .byte |
| E0955 | check | The processor would run into these bytes: {}. Move them after a jmp, rts or rti, or after the jsr whose routine reads them |
| E0956 | check | '{}' is a label of bytes, which are not instructions. Use a label with an instruction after it |
| E0957 | layout | jmp ({}) at ${} reads its high byte from ${} on the 6502, since the address ends in $FF. Move the label, or use a 'var' for the vector |
| E0958 | syntax | A function that never returns has no value to pass in a register. Remove 'using' and the register |
| E0959 | check | '-> never' is for a routine at a fixed address or an asm fn, and '{}' is neither. Remove '-> never' |
| E0960 | check | '{}' is copied into its callers, so there is nothing to jump to: an inline asm fn cannot be '-> never'. Remove 'inline' or '-> never' |
| E0961 | check | '{}' never returns, so no caller uses a register it keeps. Remove 'keeps' |
| E0962 | project | '$schema' names {}, and this compiler reads version {}. Write "https://cdn.jsdelivr.net/gh/revlayle/grousy@main/schema/labels-{}.json" |
| E0963 | check | '{}' at ${} and '{}' at ${} are 16-bit variables one byte apart, so they share only the byte at ${}. Move one of them |
| E0964 | project | 'replace' has an entry with an empty name, and it replaces the characters its name gives. Remove it, or write the characters to replace as its name |
| E0965 | syntax | An interrupt fn is never copied: code to copy into a handler is a plain 'inline fn', which a handler may call. Remove 'interrupt' |
| E0966 | syntax | A handler with 'saves' restores what the list says, so 'keeps' has no use beside it. Remove 'keeps' |
| E0967 | syntax | 'saves' belongs to 'interrupt fn': only a handler that the CPU runs saves registers. Remove 'saves' |
| E0968 | syntax | {} is listed twice after 'saves'. Remove one |
| E0969 | syntax | 'saves' lists the registers one by one, not in pairs. Write {}, {} in place of {} |
| E0970 | syntax | The CPU saves the flags itself, and rti restores them, so 'saves' lists only A, X and Y. Remove '{}' |
| E0971 | syntax | Expected a register to save (A, X or Y) or 'none', found {}. Write e.g. 'saves A, X', or 'saves none' |
| E0972 | syntax | 'none' stands alone after 'saves': the handler saves no register. Remove 'none', or the registers |
| E0973 | check | '{}' is called by '{}', and the handler that is installed saves the registers. Remove 'saves' |
| E0974 | check | This element is reached through a pointer, so it has no fixed address. Write {} + {} |
| E0975 | check | '{}' is stored as one table per field, so its records have no address. Declare it 'linear var' to store whole records |
| E0976 | check | '{}' is stored as a table of low bytes and a table of high bytes, so the two bytes of an element have no one address. Declare the array 'linear' to keep them together |
| E0977 | check | This index is known only at run time, so the element's address is not known when the program is built. Write addr({}) + {} |
| E0978 | syntax | 'changes' comes last, after the address of a routine that is already there; the compiler sees what a function with a body writes. Write it after the address, or remove it |
| E0979 | syntax | Expected an address that the routine writes to after 'changes'. Write an address or a range, as in 'changes $5E..=$CD' |
| E0980 | syntax | 'changes' comes last. Move 'keeps' and its registers before 'changes' |
| E0981 | check | This range has no address in it. Write the lower address first, and '..=' to include the last one |
| E0982 | check | An address after 'changes' must be known at compile time. Use a number or a constant |
| E0983 | check | Address ${} after 'changes' is outside memory. Use an address from $0000 to $FFFF |
| E0984 | layout | No RAM is left for variables: the memory after 'changes' covers all of {}. Use a smaller range |
| E0985 | layout | '{}' writes to {}, where the program places '{}' ({}). Move '{}' |
| E0986 | layout | '{}' writes to {}, where the build's memory map puts '{}' ({}). Add a "reserved" range for it to the build's "memory" in grousy.json |
| E0987 | syntax | '_' has no value to change: it takes a value that is not wanted. Write '_ = ...' |
| E0988 | check | '_' is not a name: it stands for a value that is not wanted. Choose another name |
| E0989 | check | '_' cannot be read: a value given to it is dropped. Declare a variable for the value |
| E0990 | check | This does nothing: the value reads no volatile memory, reads nothing through a pointer and calls no function. Remove it |
| E0991 | compile-time | Struct '{}' has no field '{}'. Use one of its fields: {} |
| E0995 | check | '{}' has {} bytes, which is not a whole number of {} records of {} bytes. Use a file whose size is a multiple of {} |
| E0996 | check | '{}' has {} byte{}, but '{}' is {}, {} bytes. Change the length to {}, or write '_' to take it from the file |
| E0997 | check | '{}' is stored as one table for each byte of a {}, so a file of whole records does not match it. Declare it with 'linear {} {}' |
| E0998 | syntax | 'excludes' belongs to 'interrupt fn': it names other handlers, which never run at the same time. Remove 'excludes' |
| E0999 | syntax | Expected the name of a handler after 'excludes', found {}. Write e.g. 'excludes game_irq' |
| E1000 | syntax | 'saves' comes before 'excludes'. Write it first: 'saves A, X excludes game_irq' |
| E1001 | check | '{}' is not an interrupt fn, so '{}' cannot exclude it: 'excludes' names handlers. Write the name of an interrupt fn, or remove it |
| E1002 | check | '{}' is this handler. Write the name of the other one |
| E1003 | check | '{}' is named twice after 'excludes'. Remove one |
| E1004 | check | '{}' is called by '{}'. Write 'excludes' on '{}' |
| E1005 | check | '{}' is called by '{}', so it is not a handler by itself. Remove it |
| E1006 | check | '{}' is a module, which has no banks. Remove '[...]' |
| E1007 | check | '@ {}' puts '{}' in its own overlay, so no area is named. Write the name of an overlay area, or of a module that is placed in one |
| E1008 | check | '{}' is a resident module, not an overlay. Place it with 'import {} @ area', or remove '@ {}' |
| E1009 | check | '{}' is in a bank of '{}', whose modules share it by its number. Write '@ {}[{}]' |
| E1010 | check | '{}' is in the overlay '{}'. Write '@ {}' |
| E1011 | check | '{}' is in the overlay '{}', and the table of an interface belongs to the overlay's own module. Write 'implements' on the import of '{}' |
| E1012 | platform | {} The board '{}' holds at most {} of the program{} ({}). Make the program smaller, or put modules in banks with 'import m @ area[n]' |
| E1013 | layout | '{}' at {} is in the cartridge's ROM ({}), which a program cannot change{}. Move it to RAM, {} |
| E1014 | project | The board '{}' has no 'variables': a program file's variables follow its code, which on the board is in ROM. Add "variables": "first..=last", the machine's RAM that is free with the board in it |
| E1015 | project | '{}' lists {}, one for each size of the image, and the board's 'rom' gives {}. Write one value for every size, or a list with one for the first area of 'rom', one for the first two, and so on |
| E1017 | layout | No RAM is left for variables: the data placed with '@' fills {}. Move some of the data, or make a reserved range smaller |
| E1018 | layout | '{}' at {} is not in the RAM for variables or a reserved area. RAM: {}; reserved: {}. Add a "reserved" range for it to the build's "memory" in grousy.json |
| E1020 | layout | {} ({}) overlaps {}, where the startup file places '{}'. Move the range, or make it smaller |
| E1021 | layout | '{}' at {} is partly in the cartridge's ROM ({}) and partly in RAM, and the startup code copies only data that is wholly in RAM. Move it wholly to RAM or wholly to ROM |
| E1022 | layout | '{}' is in the region '{}' ({}), which is partly in the cartridge's ROM ({}) and partly in RAM, and the startup code copies only data that is wholly in RAM. Move the region wholly to RAM or wholly to ROM |
| E1023 | platform | {} The free ROM of the board '{}' would hold the rest of the program, but not in one piece. Make this piece smaller (split a table or a function in two), or move the data placed with '@' that divides the ROM |
| E1024 | layout | '{}' uses '{}' at ${}{}, a routine of the machine's ROM, and the cartridge's ROM ({}) is in its place. Remove the call, or the addr() of it, or use a board that leaves the machine's ROM there |
| E1025 | project | '{}' gives zero page, $00-$FF, and {} is not in it. Use addresses below $100 |
| E1026 | project | '{}' gives 'program', the RAM that the program runs in with its variables, and '{}', which is for a program in ROM. Remove one of them |
| E1027 | project | '{}.program' is RAM that the board's startup file copies the program to, from the banks of the board's one bank window. Add "banks", one window, and "startup" |
| E1028 | project | '{}.eachBank.first' is for a board whose program runs from RAM ('program'), in place of 'last'. Use "last", the bytes at the end of every bank |
| E1029 | project | '{}.banks' gives {} banks as the fewest an image has, and {} as the most. Use a 'min' that is not above 'max' |
| E1030 | check | Bank 0 holds the startup code of the board '{}' and the start of the program. Use a bank from 1 to {} |
| E1031 | check | The board '{}' has at most {} banks, and bank 0 holds the startup code, so a module goes in bank 1 to {}, not {}. Use a number in that range |
| E1032 | layout | '{}' at {} covers the header ({}), which the board '{}' needs at the start of every bank. Move the data above it |
| E1033 | layout | '{}' at {} is in the bank window {}, and its module is in the resident program, which the board '{}' runs from RAM. Move it out of the window, or put its module in a bank with 'import m @ area[n]' |
| E1034 | platform | The program cannot run at {}: the CPU sees the banks of the board '{}' at {}. Use addresses outside the bank window, or put modules in banks with 'import m @ area[n]' |
| E1035 | layout | '{}' at {} would be copied over the startup code's copier, which runs from RAM with its pointers in $0000-${}. Place it at ${} or above |
| E1036 | check | '{}' uses the address of '{}', and '{}' is an interrupt handler in bank {} of the bank area '{}', but an interrupt can come with any bank selected. Call it from a resident interrupt fn through an interface its module implements, or import {} without '@ {}[{}]' |
| E1037 | platform | {} The board '{}' runs the program from RAM. Make the program smaller, or put modules in banks with 'import m @ area[n]' |
| E1038 | platform | The program goes on in the banks above the highest module's, which is bank {}, and needs {} banks; the board '{}' has at most {}. Use lower bank numbers for the modules |
| E1039 | check | No program area is left: the reserved and region ranges cover all of the RAM that the board '{}' runs the program in, {}. Leave room for the program |
| E1040 | layout | 'build.moves' has no value: only on a board whose program runs from RAM does the startup code copy it there. Remove it |
| E1041 | command | grousy run has no model of the bank register of the board '{}', which names none in its "run". Use an emulator of the machine to run it |
| E1042 | platform | The program needs {} banks, and the board '{}' has at most {}. Make the program smaller, or put modules together in one bank |
| W0001 | check | '@{}' is not a doc comment tag. Use @param or @returns, or write the text without '@' |
| W0002 | check | '@{}' documents a function, and this comment is not a function's. Remove the tag, or write its text without '@' |
| W0003 | check | '{}' returns nothing, so '@returns' documents nothing. Remove it |
| W0004 | check | '@param' needs the name of a parameter. Write the name after '@param' |
| W0005 | check | '{}' has no parameter '{}'. Write the name of one of its parameters after '@param' |
| W0006 | check | '@param {}' is written twice in the comment of '{}'. Remove one |
| W0007 | check | '{}' is never used. Write '_' as the loop variable |
| W0008 | check | '{}' is never used. Remove it, or start its name with '_' to keep it |
| W0009 | check | '{}' is never used. Remove it, or start its name with '_' to keep it |
| W0010 | check | '{}' is imported but not used. Remove the import |
| W0011 | platform | 'sed' does nothing on the {}, whose CPU has no decimal mode. Remove it, and use 'bcd' for decimal arithmetic |
| W0012 | check | This statement is never reached, since {}. Remove it |
| W0013 | layout | '{}' saves {}, which nothing in it changes. Write 'saves none' |
