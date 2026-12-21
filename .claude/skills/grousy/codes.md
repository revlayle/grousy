# Message codes

Every error and warning has a code (`"code"` in `grousy --json`): `E` for errors, `W` for warnings. A code
names one kind of message and is never used for another. `{}` stands for a value the message puts in: a
name, a type, a number. `{the assert's text}` is the text a program's own `assert` gives. The fix, when the
message has one, follows the problem.

| Code | Message |
|---|---|
| E0001 | '{}' must be in zero page, but it belongs to the overlay {}, whose variables are set by loading its file, and zero page is not part of the file. Use a local variable in the function that needs it, name a zero-page address (var p: ptr u8 @ $FB), or move the variable to the main file |
| E0002 | '{}' must be in zero page, since it is {}, so it cannot be placed with '@ align({})'. Remove '@ align({})' |
| E0003 | Zero page is full: {} need {} bytes, {} are free. Users: {}. Remove '@ zp' from some of them |
| E0004 | '{}' ({} bytes) would cross the end of a zero-page range at ${}. Zero-page ranges: {}. Join the ranges or reorder the variables |
| E0005 | '{}' at {} overlaps '{}' at {} in '{}'. Move one of them, with '@ {} + offset' |
| E0006 | {} '{}' ({}, {} bytes) is full: '{}' needs {} bytes at ${}, {} are left. Place it elsewhere or make the {} larger |
| E0007 | {} {} bytes, and no program area has room for them in one piece (code is never split across areas). Areas: {}. Make an area larger, or split the code into smaller functions |
| E0008 | No program area is left: the data placed with '@' fills {}. Move some of the data, or make an area larger |
| E0009 | The {} ({} bytes) must be at the start of the first program area, but it does not fit in {}. Make the first area larger |
| E0010 | Bank {} of '{}' needs {} bytes, but a bank has {}: {}. Move a module to another bank, or make one smaller |
| E0011 | '{}' ({}) and '{}' ({}) are placed at overlapping addresses. Move one of them |
| E0012 | p[i] needs the Y register, which '{}' keeps. Remove 'keeps Y' from '{}', or read the pointer outside it |
| E0013 | p[i] needs the Y register, which holds a loop variable. Use 'using X' for that loop |
| E0014 | No free index register: X and Y are both held, by a loop variable or a function's 'keeps'. Remove 'using' from the loop or a register from 'keeps' |
| E0015 | No free index register: X and Y are both used by loop variables. Remove 'using' from one of the loops |
| E0016 | '{}' is an interrupt fn that only the CPU runs, and it saves and restores what it changes, so 'keeps' has no use. Remove 'keeps' |
| E0017 | This calls a routine that can change {}, which '{}' keeps. Remove 'keeps {}' from '{}', or leave out the call |
| E0018 | '{}' can change {}, which '{}' keeps. Write 'keeps {}' on '{}' if it leaves {} alone, or remove 'keeps {}' from '{}' |
| E0019 | This changes {}, which '{}' keeps ('{}'). Change the statement so that it leaves {} alone, or remove 'keeps {}' from '{}' |
| E0020 | An 'indexed match' needs X or Y to index its table, but both hold loop variables here. Use a plain 'match', or free a register |
| E0021 | '{}' did not finish after {} steps (called from {}). Check its loops for one that never ends |
| E0022 | This list did not finish after {} steps. Use a shorter range |
| E0023 | A string is not a compile-time value. Use a list of numbers, or read the bytes from data |
| E0024 | A struct literal is not a compile-time value. Use the value of each field, e.g. a list of numbers |
| E0025 | Unknown member '.{}'. Use .lo and .hi of a number in a const fn |
| E0026 | 'as' converts runtime types, which a const fn does not have. Use '& $FF' for 8-bit behavior, or round(x), floor(x), ceil(x) or trunc(x) for a real |
| E0027 | '{}' is a label of an asm block. Pass it as an argument on the generator's call line |
| E0028 | '{}' is not a label of this block. Use a label the block places, e.g. '{}:' |
| E0029 | This is not a compile-time value. Use numbers, reals, bools, arrays, constants and const fn calls |
| E0030 | '{}' is not declared. Check the spelling, or declare it |
| E0031 | Only arrays can be indexed. Use an array, or a data table |
| E0032 | Index {} is outside the array (length {}). Use an index from 0 to {} |
| E0033 | This element is {}, but the list's first one is {}. Use one kind of value in a list |
| E0034 | An array has at most 65536 elements. Use a shorter range |
| E0035 | The step is 0, so the loop would never end. Use a step other than 0 |
| E0036 | '!' needs a bool, not {}. Use '~' to flip the bits of an int |
| E0037 | '~' needs an int, not {}. Use round() or floor() to make a real an int |
| E0038 | '{}' needs a number, not {}. Use '!' to negate a bool |
| E0039 | A label's address is decided when the program is placed, so the const fn cannot use it with '{}'. Use the label alone, plus or minus an int, or in an emit operand as .lo / .hi |
| E0040 | '{}' works on the bits of ints. Use '{}{}' for bools |
| E0041 | '{}' needs numbers, not {}. Use an int or a real |
| E0042 | Division by zero. Check the divisor |
| E0043 | The shift count is {}. Use a count from 0 to 63 |
| E0044 | Division by zero. Check the divisor |
| E0045 | '{}' works on ints, not reals. Use round(x), floor(x), ceil(x) or trunc(x) to make an int first |
| E0046 | {} has no real value for these numbers. Use other values |
| E0047 | {} gives a real too large for 64 bits. Use smaller values |
| E0048 | {} is a real here, but needs an int. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0049 | {} is {} here, but needs an int. Use an int value |
| E0050 | {} needs a bool, not {}. Compare instead, e.g. 'n != 0' |
| E0051 | {} is a real, but an int is expected. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0052 | {} is {}, but {} is expected. Change the value, or the declared type |
| E0053 | '{}' is a variable, not a function. Remove the () |
| E0054 | '{}' returns no value. Give it a return type, or call it on a line of its own |
| E0055 | len() takes one array. Pass the array, e.g. len(t) |
| E0056 | len() needs an array. Use sizeof() for the size of a type |
| E0057 | sizeof() takes one type name. Write e.g. sizeof(Enemy) |
| E0058 | addr() in a const fn takes the name of a global, data or function. Write e.g. addr(buffer) |
| E0059 | '{}' is a variable of the const fn, which has no address. Use addr() with a global, data or a function |
| E0060 | include_bytes() can only be the value of data. Declare the data, and read it in the const fn |
| E0061 | '{}' is not declared. Check the spelling, or declare it as a const fn |
| E0062 | {}() takes {} argument{}, not {}. Pass {} |
| E0063 | {}() needs a number, not {} |
| E0064 | An array has 0 to 65536 elements, not {}. Use a smaller count |
| E0065 | sqrt() of a negative number ({}) has no real value. Use a number of 0 or more |
| E0066 | {}() of {} has no real value. Use a number above 0 |
| E0067 | {}() takes two or more numbers. Pass at least two |
| E0068 | {}() gives {}, outside the signed 64-bit range of int. Use a smaller value |
| E0069 | '{}' emits assembly, so it returns no value. Call it on a line of its own in an asm block |
| E0070 | '{}' takes {}, not {}. Pass {} |
| E0071 | Const fn calls are nested more than {} deep here, through '{}'. Use a loop instead of calling '{}' from itself |
| E0072 | '{}' ends without returning a value. Add a 'return' at its end |
| E0073 | '{}' is declared with {} elements, but its value has {}. Write [{}; _], or give {} values |
| E0074 | An array has 0 to 65536 elements, not {}. Use a smaller length |
| E0075 | '{}' needs an initial value. Write 'var {}: {} = ...' |
| E0076 | An assert condition is a bool. Write a comparison, e.g. COUNT <= 64 |
| E0077 | This statement cannot run at compile time. Remove it from the const fn |
| E0078 | A const fn assigns only its own variables and their elements. Declare a variable in the const fn, and return its value |
| E0079 | '{}' is not a variable of this const fn, which changes only its own variables. Declare a local copy: 'var my_{} = {}' |
| E0080 | '{}' is {}, which cannot be changed. Declare a variable with 'var' for a value that changes |
| E0081 | {}() is not a generator. Name a const fn that emits assembly on this line, or use the value in an operand |
| E0082 | '{}' is not declared. Check the spelling, or declare it as a const fn |
| E0083 | '{}' returns a value, so it is not a generator, which emits assembly. Use its value in an operand, e.g. 'lda #{}(...)' |
| E0084 | 'emit' adds instructions to the asm block that calls the generator, but this evaluation is not a generator call. Call the generator on a line of its own in an asm block |
| E0085 | '{}' returns a value, so the const fns it calls cannot emit assembly. Call the generator from an asm block instead |
| E0086 | Label '{}' is defined twice in this emit. Rename one |
| E0087 | '{}' is not a label variable. Make one with 'var {} = label()', or write a local label '.{}:' |
| E0088 | '{}' is not a label() value, so it cannot be placed. Make one with 'var {} = label()' |
| E0089 | '{}' is the address of '{}', which is already placed. Use label() for a new label |
| E0090 | '{}' is placed by the calling block. Use label() for a new label |
| E0091 | '{}' is a label plus an offset of {}, which cannot be placed. Place the label itself, made with label() |
| E0092 | This label() is placed twice, first at {}. Place it once |
| E0093 | The generator emitted more than {} lines, more than fit in memory. Check its loops |
| E0094 | Label '{}' is not defined in this emit. A generator cannot use the labels of the asm block that calls it; Pass a label() value instead |
| E0095 | This operand is a real. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0096 | This operand is {}, but an instruction takes a number, an address or a label. Use round() for a real number |
| E0097 | '{}' is a runtime type. Use int; the value is checked when it leaves the const fn |
| E0098 | '{}' is not a compile-time type. Use int, real, bool, label or an array of them |
| E0099 | A pointer is a runtime type. Use int for an address; the value is checked when it leaves the const fn |
| E0100 | '{}' is used as jmp ({}+...), and at every multiple of ${} a vector in it would start at $xxFF, where the 6502 reads it wrongly. Use a smaller alignment, or move the vector in the data |
| E0101 | The variables after the program ({} bytes) must start where '{}' is at a multiple of ${}, and no program area has room for them there. Make a program area larger, or use a smaller alignment |
| E0102 | '{}' is used as jmp ({}{}) and was placed so that the vector starts at $FF, where the 6502 reads it wrongly. Place it at a fixed address whose low byte is not $FF |
| E0104 | The export table at {} is not in a program or reserved area. Program areas: {}; reserved: {}. Give it an address in one of them |
| E0105 | '{}' at {} is in the overlay area {} ({}), but it belongs to the resident program. Fixed data in an overlay area belongs in an overlay module, which is loaded there. Move it to that module |
| E0106 | '{}' at {} is not in a program or reserved area. Program areas: {}; reserved: {}. Add a "reserved" range for it to the build's "memory" in grousy.json |
| E0107 | '{}' at {} overlaps the program and its variables at {}. Move '{}', or make the program smaller |
| E0108 | '{}' at {} overlaps the overlay {} at {}, which is loaded there. Declare it 'volatile var {}' if the overlap is intended; otherwise name the overlay's own variable ({}.name) or move '{}' out of the overlay's area |
| E0109 | '{}' at {} overlaps the variables the compiler placed in region '{}' at {}. Move '{}', or place it with the region |
| E0110 | '{}' at {} overlaps the data '{}' at {}. Move one of them |
| E0111 | '{}' at {} overlaps '{}' at {}, which the compiler placed in zero page. Move '{}' out of {} |
| E0112 | '{}' at {} is outside the cartridge's ROM ({}), and the image cannot put bytes in RAM. Make it a 'var' with an initial value and no fixed address, which the startup code copies to RAM, or place it in ROM |
| E0113 | '{}' at {} covers the reset vector (${}), which belongs to the startup code: reset sets up the machine and then calls main. Remove the data, and start the program in main |
| E0114 | '{}' at {} covers the reset stub ({}), which the board '{}' needs at the end of every bank. Move the data below it |
| E0115 | The {} vector (${}) points to '{}' in bank {} of the bank area '{}', but an interrupt can come with any bank selected. Call it from a resident interrupt fn through an interface its module implements, or import {} without '@ {}[{}]' |
| E0116 | The system file is {} bytes, but ProDOS loads it at ${} and it may reach only ${} ({} bytes). Make the program smaller, or move data out of it |
| E0117 | The startup code copies the program's areas from the system file, which ProDOS loads at ${}, to their places, but every order of the copies overwrites bytes of the file before they are copied (the area at {} first). Start the first program area at ${}, or place the areas further from ${}-${} |
| E0118 | The area at {} would overwrite the startup code that copies the areas into place, which runs at {} in the system file. Start the first program area at ${}, or leave {} out of the program areas |
| E0119 | Label '{}' is defined twice in this block. Rename one of them |
| E0120 | '{}' is a function, which runs on the 6502. Call it with 'jsr {}' |
| E0121 | Label '{}' is not defined in this asm block. Define it with '{}:' on a line of the block |
| E0122 | '{}' is passed in register {}; Use the register directly |
| E0123 | '{}' lives in register {}; Use the register directly |
| E0124 | Unknown member '.{}'; assembly only has .lo and .hi, and fields of struct variables. Use one of those |
| E0125 | In assembly, a field must belong to a struct variable (lda player.hp). Fields through a pointer or in an array of structs have no fixed address. Read them with an index register: ldy #offset(T.field) and lda (p),y |
| E0126 | .{} of a value that is already one byte. Remove one '.{}' |
| E0127 | In assembly, an address can only have a constant added or subtracted. Write e.g. name+1 or (name+1).hi |
| E0128 | Only numbers can be negated or inverted. Use a constant here, not an address |
| E0129 | An assembly operand must be a constant, or the name of a variable, function or .label. Declare a constant for a computed value |
| E0130 | Division by zero. Check the divisor |
| E0131 | Shift count must be 0 to 63. Use a count in that range |
| E0132 | Assembly operands can only use + - * / % & \| ^ << >>. Declare a constant for anything else |
| E0133 | Offset {} from an address is outside memory. Use a smaller offset |
| E0134 | '{}' needs an operand. Write one after it, e.g. {} #0 or {} name |
| E0135 | '{}' has no immediate mode (#). Remove '#' to use the address, or use another instruction |
| E0136 | #{} does not fit in a byte. Use a value from -128 to 255, or .lo and .hi of it |
| E0137 | An address has two bytes. Write #name.lo or #name.hi |
| E0138 | '{}' needs a label. Use one, as in '{} .loop' |
| E0139 | .lo and .hi give a byte value, not an address. Use it as an immediate: #name.lo |
| E0140 | Address {} is outside memory. Use an address from $0000 to $FFFF |
| E0141 | '{}' takes no operand. Remove it |
| E0142 | '{}' has no {} mode. Use another addressing mode or instruction |
| E0143 | '{}' has no (address) mode. Write (pointer),y to read through a pointer |
| E0144 | '{}' has no {} mode. Use another addressing mode or instruction |
| E0145 | {} needs a zero-page address ($00-$FF), not ${}. Use a variable in zero page |
| E0146 | {} needs a zero-page address, not a {}. Use a variable in zero page |
| E0147 | {} needs a pointer in zero page, but '{}' is data, not a pointer. Declare one, as in 'var p: ptr u8 = addr({})', and use (p),y |
| E0148 | {} needs a zero-page address, but '{}' is data, which is never in zero page. Use another addressing mode, or a variable in zero page |
| E0149 | {} needs a zero-page address, but '{}' is at ${}. Place it in zero page ('@ zp' or an address below $100) |
| E0150 | 'jsr' calls a subroutine, which can change {}, the register of the loop variable. Remove 'using {}' from the loop, or call a routine that keeps {} |
| E0151 | This changes {}, which holds the loop variable. Remove 'using {}' from the loop, or leave {} unchanged |
| E0152 | '{}' is an interrupt handler: it ends with rti, so jsr cannot call it. Install its address instead: lda #{}.lo |
| E0153 | '{}' is inline: it is copied into each Grousy caller and has no address of its own. Call it from Grousy, or remove 'inline' |
| E0154 | '{}' takes '{}' in memory, which assembly cannot set. Pass it in a register ({}: {} using A), or call {} from Grousy |
| E0155 | jmp (...) at ${} reads its high byte from ${} on the 6502, since the address ends in $FF. Move '{}' |
| E0156 | '{}' is data, which is read-only. Declare it with 'var' to change it |
| E0157 | Loop variable '{}' cannot be changed inside the loop. Use a 'while' loop to change the counter yourself |
| E0158 | '{}' is a bank area, so the import names the bank the module goes in. Write '@ {}[0]', or another bank's number |
| E0159 | The bank's number must be known at compile time. Use a number or a constant |
| E0160 | Bank {} is the fixed bank when the image has {} banks, and it holds the resident program at {}. Use a bank from 0 to {} |
| E0161 | The board '{}' has at most {} banks, the last {} fixed, so a module goes in bank 0 to {}, not {}. Use a number in that range |
| E0162 | The vector '{}' names '{}', and {}. Select banks in main only |
| E0163 | The interrupt handler '{}' reaches '{}' ({}), and {}. Select banks in main only |
| E0164 | '{}' in an inline asm fn would end the function that calls it, since the code is copied there. Remove it: the code simply runs on after the copy |
| E0165 | '{}' can reach its end without returning a value. Add a 'return' at the end |
| E0166 | Only a function call can be used as a statement. Assign the value to a variable, or remove it |
| E0167 | 'break' and 'continue' must be inside a loop. Use 'return' to leave the function |
| E0168 | '{}' does not return a value. Remove the value, or give the function a return type |
| E0169 | '{}' must return a {} value. Write the value after 'return' |
| E0170 | '{}' in an asm fn has no initial value: the assembly sets it. Remove the value and store it in the assembly |
| E0171 | Local variable '{}' needs an initial value. Write one: var {}: {} = 0 |
| E0172 | A struct cannot have an initial value. Assign its fields |
| E0173 | An initial value for a local array is not supported yet. Assign the elements, or use a global or data |
| E0174 | Structs are never copied, so a struct cannot be assigned. Assign its fields one by one, or copy the memory with mem.copy |
| E0175 | The left side of an assignment must be a variable, an array element, a field, or .lo/.hi of one. Assign to one of those |
| E0176 | Whole arrays cannot be assigned. Assign the elements in a loop, or copy the memory with mem.copy |
| E0177 | '{}' does not work on pointers; only '+=' and '-=' do. Convert the pointer with 'as u16' for other operators |
| E0178 | '{}' needs a number on the left. Use a number variable, or '=' with the whole value |
| E0179 | Expected {}, found {}: '{}' is {}. Convert with 'as {}' |
| E0180 | Expected {}, found {}. Convert with 'as u16' |
| E0181 | {} does not fit in {} ({} to {}), the type of {}, which it is combined with. {} |
| E0182 | '{}' is data, which is read-only. Declare it with 'var' to change it |
| E0183 | Loop variable '{}' cannot be changed inside the loop. Use a 'while' loop to change the counter yourself |
| E0184 | '{}' is data, which is read-only. Declare it with 'var' to change it |
| E0185 | Loop bounds must be numbers. Use integer values, or convert with 'as' |
| E0186 | A loop from a negative bound counts with a signed variable, but the other bound is {}. Convert it with 'as {}' |
| E0187 | 'step' must be a non-zero constant, or a u8 variable in a loop that counts up with a u8 counter. Use one of those |
| E0188 | 'step' must be between -127 and 127. Use a smaller step, or a 'while' loop |
| E0189 | A step of {} goes the wrong way from {} to {}. Change the sign of the step, or swap the bounds |
| E0190 | A loop variable can only use X or Y. Write 'using X' or 'using Y' |
| E0191 | {} {} loop variable does not fit in {}. Remove 'using {}', or use bounds that fit in {} |
| E0192 | {} is already used by an enclosing loop. Use the other index register, or leave out 'using' |
| E0193 | The loop body calls a function, which can change {}. Remove 'using {}', or call only routines that keep {} |
| E0194 | A variable step must be a u8, but this is {}: a variable step cannot be negative. Use a constant negative step to count down |
| E0195 | A variable step must be a u8, but this is {}. Convert with 'as u8' if it always fits |
| E0196 | A variable step needs a u8 loop counter, but the bounds are {}. Use a constant step, or u8 bounds |
| E0197 | The loop reaches {}, past the end of '{}' (length {}). Make the loop stop before {} |
| E0198 | 'match' on a 16-bit value is not supported yet. Match on .lo or .hi, or use if / else if |
| E0199 | 'match' needs a u8 or i8 value, not {}. Convert it with 'as u8', or use if / else if |
| E0200 | This arm can never run: '_' above it matches every value. Put '_' last |
| E0201 | The range {}..={} is empty; Write the smaller value first |
| E0202 | {} is already matched at {}; each value may appear in one pattern only. Remove it from one of the patterns |
| E0203 | An 'indexed match' needs at least one pattern besides '_': its table covers the values from the lowest pattern to the highest. Add a pattern, or remove 'indexed' |
| E0204 | A match pattern must be a constant: a number, a character or a const. Use if / else if to compare with a variable |
| E0205 | A condition must be bool, not {}. Compare it, e.g. 'x != 0' |
| E0206 | '{}' is a built-in function; Choose another name |
| E0207 | A const fn's parameter is a name and a compile-time type. Write 'n: int' |
| E0208 | A const fn runs at compile time, so '{}' is in no register. Remove 'using {}' |
| E0209 | Parameter '{}' is declared twice. Rename one of them |
| E0210 | A const fn runs at compile time, so its value is in no register. Remove 'using {}' |
| E0211 | A const fn takes and returns arrays of any length. Write '_' for the length, e.g. '[int; _]' |
| E0212 | '{}' is already declared at {}. Use another name |
| E0213 | '{}' is already declared at {}. Use another name |
| E0214 | A const fn's array holds compile-time values, stored nowhere. Remove 'linear' or 'indexed' |
| E0215 | '{}' exists only at compile time, so it has no address. Remove the '@' |
| E0216 | '{}' needs an initial value. Write 'var {} = ...' |
| E0217 | Only a function call can be used as a statement. Assign the value to a variable, or remove it |
| E0218 | A const fn's loop runs at compile time, with its variable in no register. Remove 'using {}' |
| E0219 | 'break' and 'continue' must be inside a loop. Use 'return' to leave the function |
| E0220 | '{}' returns no value. Remove the value, or give it a return type, e.g. 'const fn {}(...) -> int' |
| E0221 | '{}' must return {} value. Write the value after 'return' |
| E0222 | '{}' returns a value, so it cannot emit assembly: a generator returns nothing. Move the emit into a const fn with no return type |
| E0223 | A generator is called as a statement of the const fn, not inside 'emit'. Move '{}(...)' out of the emit |
| E0224 | A const fn runs at compile time, so it cannot run assembly. Use 'emit { ... }' to generate assembly where the const fn is called |
| E0225 | This statement cannot run at compile time. Remove it from the const fn |
| E0226 | {} is a real number, which exists only at compile time. Use a constant or a const fn to compute the value, e.g. 'const K = round({} * 40)' |
| E0227 | A list built with 'for' is computed at compile time. Use a 'for' loop to fill the array at runtime |
| E0228 | 'repeat' builds an array at compile time. Use a 'for' loop to fill the array at runtime |
| E0229 | '{}' is a generator, which emits assembly. Call it on a line of its own in an asm block |
| E0230 | '{}' is a const fn, which runs only at compile time. Use it in a constant, in data or in a global's initial value |
| E0231 | {}() works only at compile time. Use it in a constant, in data, in a global's initial value or in a const fn |
| E0232 | '{}' is a real number, which exists only at compile time. Use it in a constant or a const fn, e.g. 'const {}_40 = round({} * 40)' |
| E0233 | This value exists only at compile time. Use it in a const, data or a const fn |
| E0234 | '{}' is an array, which a const cannot hold. Use data, e.g. 'data {}: [u8; _] = ...' |
| E0235 | '{}' is the real number {}, which has no runtime type. Remove the type to keep a real constant, or use round(x), floor(x), ceil(x) or trunc(x) |
| E0236 | This value is the real number {}, but an int is expected here. Use round(x), floor(x), ceil(x) or trunc(x) to make it an int |
| E0237 | This value is an array of {}, which only data or a global array can hold. Use it as their initial value, e.g. 'data t: [u8; _] = ...' |
| E0238 | A label() value is only for emit in a generator. Use it in a const fn that emits assembly |
| E0239 | This value is a label, an address decided when the program is placed, so a constant cannot hold it. Use addr() in the initial value of a var or data, or pass the label to a generator |
| E0240 | This value is not an array. Use a list, a string or a const fn that returns an array |
| E0241 | Expected {} values, found {}. Change the length to {}, or write '_' to take it from the value |
| E0242 | A compile-time array holds numbers or bools, so it cannot fill a table of {}. Use a table of numbers |
| E0243 | Element {} is {}, but the table holds bool. Use true and false |
| E0244 | Element {} is the real number {}, which needs rounding to fit in {}. Use round(x), floor(x), ceil(x) or trunc(x) |
| E0245 | Element {} is {}, but the table holds {}. Use round() or floor() for a real number |
| E0246 | Element {} is {}, which does not fit in {} ({} to {}). Use '& $FF' to keep the low byte, or a wider element type |
| E0247 | '{}' is a function, not a value. Use addr({}) for its address |
| E0248 | '{}' is a variable, which a const fn cannot read. Use a const or data |
| E0249 | '{}' is a variable, whose value is not known at compile time. Use a const or data |
| E0250 | '{}' is a const fn; Call it with () |
| E0251 | '{}' is a function, not a value. Use addr({}) for its address |
| E0252 | '{}' is a struct type, not a value. Use sizeof({}) for its size |
| E0253 | '{}' runs on the 6502, so compile-time code cannot call it. Use a const fn |
| E0254 | '{}' runs on the 6502, so compile-time code cannot call it. Use a const fn |
| E0255 | '{}' is a {}, not a function. Remove the () |
| E0256 | addr({}) is a label, decided when the program is placed, so it cannot be part of a constant. Use it in a generator's emit |
| E0257 | '{}' is a constant, which has no address. Use the constant itself |
| E0258 | '{}' is a {}, which has no address. Use addr() with a global, data or a function |
| E0259 | '{}' holds structs, which are not compile-time values. Read a table of numbers |
| E0260 | '{}' holds addresses, which are decided after compile-time evaluation. Read a table without addr() |
| E0261 | '{}' is read while its own initial value is computed, so it depends on itself. Give it a value that does not read '{}' |
| E0262 | Only the program's main file has 'fn main()'; '{}' is a module. Rename the function |
| E0264 | Only the program's main file may export functions; '{}' is a module. Move the 'export' line to the main file |
| E0268 | The {} '{}' has the name of {}, so '@ {}' would be ambiguous. Rename the region |
| E0269 | '{}' is an overlay area, which holds one module at a time, loaded from disk; it has no banks. Remove '[...]' |
| E0270 | '{}' is a region, not an overlay area; '@' on an import names an area of the build's "overlays". Use the name of an overlay area |
| E0271 | The build's map has no overlay area '{}'. Add "overlays": { "{}": "first..=last" } to the build's "memory" |
| E0272 | A binary's jump table is at the start of its first program area, so its 'export' line has no address. Remove the '@' and the address, or add 'fn main()' for a program whose table plug-ins call |
| E0273 | 'main' must have no parameters and no return value. Remove them |
| E0274 | 'main' must have a body. Remove the address and write the body |
| E0275 | 'main' cannot be an interrupt handler; Give the handler another name |
| E0276 | 'main' cannot be inline: nothing calls it. Remove 'inline' |
| E0277 | A program with 'main' cannot export functions without an address. Give the table an address in ROM ('export f @ $E000'), or remove the 'export' line |
| E0278 | A program with 'main' cannot export functions without an address: 'export' alone builds a binary for another program to call, which has no 'main'. Give the table an address for plug-ins to call ('export f @ $0900'), or remove 'main' |
| E0279 | '{}' is not a function, so it cannot be exported. Remove it from the export line |
| E0280 | '{}' is not declared; 'export' names functions of the main file. Declare it there, or remove it from the export line |
| E0281 | 'setup' is the name of the binary's startup entry (entry 0 of the jump table). Rename the function |
| E0282 | 'main' is where the program starts; plug-ins cannot call it. Remove it from the export line |
| E0283 | '{}' is exported twice. Remove one |
| E0284 | '{}' is an interrupt handler, which the CPU calls through a vector; it cannot be an entry of the jump table. Export a plain function that does the work |
| E0285 | '{}' is inline: it has no code of its own to put in the jump table. Remove 'inline' |
| E0286 | '{}' is a routine at a fixed address, not part of this binary. Remove it from the export line |
| E0287 | '{}' takes '{}' in memory, which {} cannot set. Pass it in a register ({}: {} using A) |
| E0288 | The address of the export table must be known at compile time. Use a constant, such as $0900 |
| E0289 | The export table ({} bytes) at ${} does not fit in memory. Use a lower address |
| E0290 | {} has no 'setup' routine. The host calls setup first, at entry 0 of the jump table. Declare 'fn setup() @ ${}' in {} |
| E0291 | '{}.setup' is at ${}, but setup is entry 0 of the jump table, at the start of the binary's first program area (${}). Move setup to ${} in {}, or start the first program area at ${} |
| E0292 | '{}.setup' must take nothing and return nothing: it is the binary's startup code. Remove its parameters and return value |
| E0293 | 'setup' is the name of the binary's startup entry (entry 0 of the jump table). Rename the function |
| E0294 | '{}.{}' at ${} overlaps the entry before it: each entry of the jump table is a 3-byte jmp, from ${}. Move it to ${} or later |
| E0295 | '{}.{}' at ${} is outside the binary's first program area {}, where the jump table is. Move it in {} to the table, after the entry before it |
| E0296 | '{}.{}' has fixed inputs, which a function of the binary cannot receive. Declare them as parameters in registers |
| E0297 | '{}' is this binary's data '{}'. Use '{}' |
| E0298 | '{}' is this module's data '{}'. Use '{}' |
| E0299 | The build's map depends on itself: a constant it uses needs a variable placed in one of its regions. Give that constant a value that does not use the variable |
| E0300 | A memory range must be known at compile time. Use numbers and constants |
| E0301 | '{}' is the name of an imported module; Choose another name |
| E0302 | '{}' is already declared at {}. Rename one of them |
| E0303 | '{}' depends on itself: {}. Give one of them a value that does not use the others |
| E0304 | '{}' is a module; Use the names in it as {}.name |
| E0305 | '{}' is not declared. Check the spelling, or declare it |
| E0306 | '{}' is a field, not a function; only functions can be called. Remove the () |
| E0307 | '{}' is not a function: '{}' is a {}, not a module. Check the spelling of the module name |
| E0308 | '{}' is private to the module {}; only code in {} can use it. Remove 'private' there, or use another of its functions |
| E0309 | '{}' cannot be used in a declaration of {}: {} and {} import each other, and {} is declared after {}. Move {} to {}, or to a module both import |
| E0310 | '{}' is not declared. Check the spelling, or declare it in {} |
| E0311 | '{}' is tile data in the chr area '{}', in the PPU's memory, which the CPU cannot read. Use addr({}) for its PPU address, or len({}) |
| E0312 | '{}' belongs to {}, which is {} as {}. They are never loaded together and share their memory. Keep shared state in a resident module or the main file |
| E0313 | The main file has no module header; 'module' is only for modules that have parameters. Remove the header |
| E0314 | The module header says '{}' but the file is {}.grousy; the name must match the file. Rename one of them |
| E0315 | Module '{}' has no parameters (it has no 'module {}(...)' header). Remove the arguments from the import |
| E0316 | Module '{}' has no parameter '{}'; its parameters are {}. Use one of those names |
| E0317 | Parameter '{}' is set twice. Remove one |
| E0318 | A module parameter is an integer type or bool. Use u8, i8, u16, i16 or bool |
| E0319 | '{}' cannot be used in a parameter value, since it does not check without the rest of the program: {}. Write the value as a number |
| E0320 | '{}' is not a constant that a parameter value can use: a parameter value uses literals and the main file's constants that do not depend on imported modules. Write the value as a number, or check the spelling |
| E0321 | The value of parameter '{}' is not known at compile time. Use numbers and constants |
| E0322 | An assert condition is a bool. Write a comparison, e.g. COUNT <= 64 |
| E0323 | An assert condition must be known at compile time. Use constants, sizeof and len |
| E0324 | {the assert's text} (assert at {}) |
| E0325 | A constant cannot be a struct. Declare it as data: 'data {} = {} { ... }' |
| E0326 | The value of '{}' is not known at compile time. Use numbers and constants, or a var for a value computed at run time |
| E0327 | Constants must be numbers or bool. Use data for an array or a string |
| E0328 | '{}' is a built-in function; Choose another name |
| E0329 | Fixed inputs are only for routines at a fixed address. An asm fn sets up its inputs in its own code. Remove it |
| E0330 | Fixed inputs are only for routines at a fixed address (fn name(...) @ $addr). Give the parameter a name and a type: 'name: type' |
| E0331 | A struct cannot be passed to a function, since structs are never copied. Pass a pointer (ptr {}) or an index |
| E0332 | Parameters must be numbers or bool. Pass a pointer to an array: ptr u8 |
| E0333 | Parameter '{}' is declared twice. Rename one of them |
| E0334 | Register {} is used by more than one parameter. Use another register for one of them |
| E0335 | Parameter '{}' of an inline asm fn must be passed in a register (using A, X, Y, AX, AY or XY): it is copied into each caller, which has no memory for it. Add 'using A', 'using X' or 'using Y' |
| E0336 | Parameter '{}' must be passed in a register (using A, X, Y, AX, AY or XY): a routine at a fixed address has no memory for parameters. Add 'using A', 'using X' or 'using Y' |
| E0337 | A function cannot return a struct, since structs are never copied. Return a pointer (ptr {}) or an index |
| E0338 | Functions can only return numbers or bool. Return a pointer to an array: ptr u8 |
| E0339 | Only an asm fn, an inline asm fn or a routine at a fixed address can return a bool using overflow: no instruction sets the V flag, so a fn cannot 'return true' in it. Return it using carry, zero or negative |
| E0340 | 'using' needs a return type. Write it before 'using': -> u8 using A |
| E0341 | A fixed input must be a constant. Use a number, true, false or a const |
| E0342 | The carry takes true or false. Write 'true using carry' or 'false using carry' |
| E0343 | A fixed input goes in A, X, Y or the carry, not {}. Use one of those |
| E0344 | The carry is set more than once. Remove one |
| E0345 | Register {} is used by more than one parameter. Use another register for one of them |
| E0346 | The address must be known at compile time. Use a number or a constant |
| E0347 | Address ${} is outside memory. Use an address from $0000 to $FFFF |
| E0348 | 'keeps' lists the registers A, X and Y, not {}. Flags always count as changed. Remove {} |
| E0349 | {} is listed twice after 'keeps'. Remove one |
| E0350 | '{}' returns a value in {}, so it cannot keep {}. Remove {} from 'keeps' |
| E0351 | A {} value cannot be passed using {}. Use {} |
| E0352 | '{}' is a long byte array ({} bytes), which is zeroed at startup and has no initial value. Fill it at run time, or declare it with 'data' |
| E0353 | '{}' is noinit, so it cannot have an initial value. Leave out one or the other |
| E0354 | '{}' is at a fixed address, which is never zeroed; Leave out 'noinit' |
| E0355 | Data must be an array, a string or a struct, unless it is placed with '@'. Use 'const' for a single value |
| E0356 | A variable at a fixed address cannot have an initial value. Assign it at the start of main, or use data |
| E0357 | A variable in a region cannot have an initial value: the region is not part of the program file. Assign it at the start of main |
| E0358 | This value is a [u8; {}] array, but '{}' is {}. Change the type to [u8; {}] |
| E0359 | Expected {} bytes, found {}. Change the length to {}, or write '_' to take it from the value |
| E0360 | A string must have at least one character. Write at least one |
| E0361 | '{}' has no code in the {} encoding. Write the byte as \$NN |
| E0362 | include_bytes() takes a file name in quotes. Write include_bytes("file.bin") |
| E0363 | Cannot read '{}' ({}): {}. Check the file name, relative to the source file |
| E0364 | '{}' is empty. Use a file with at least one byte |
| E0365 | 'indexed' is for arrays of structs, e.g. 'indexed var list: [Enemy; 20]'. Arrays of numbers are indexed directly. Remove 'indexed' |
| E0366 | An indexed array is at most 256 bytes, so that every byte is reachable with an 8-bit offset; '{}' is {} ({} records of {}). Use fewer records, or step through it with a pointer |
| E0367 | 'linear' is for arrays of 16-bit values or structs, e.g. 'linear var pts: [u16; 32]' or 'linear var list: [Enemy; 8]'. Remove 'linear' |
| E0368 | 'linear' is only for arrays of 16-bit values or structs: the elements of a {} are one byte each, so they are already stored in order. Remove 'linear' |
| E0369 | A linear array of 16-bit values has at most 128 elements, so that the doubled index fits in a register; '{}' has {}. Leave out 'linear' to store it split |
| E0370 | '{}' needs a type or an initial value. Write one: var {}: u8 |
| E0371 | Data arrays need a written type. Write data {}: [u8; _] = [...], where '_' takes the length from the list |
| E0372 | Array variables need a written type. Write var {}: [u8; _] = [...], where '_' takes the length from the list |
| E0373 | An array must be initialized with [ ... ]. Write the elements in brackets |
| E0374 | Expected {} values, found {}. Change the length to {}, or write '_' to take it from the list |
| E0375 | A global's initial value must be known at compile time. Assign it at the start of main instead |
| E0376 | Expected {}, found a {} literal. Use a struct literal only for a struct |
| E0377 | {} is {}, an address, not a {}. Declare the record as data and write '{}' |
| E0378 | A {} is initialized with a struct literal. Write '{} { {} = ... }' |
| E0379 | '{}' is not a struct, so '{} { ... }' is not a struct literal. Check the spelling of the struct name |
| E0380 | This is a {} literal, but the value here is a {}. Write '{} { ... }' |
| E0381 | '_' is padding, which has no value; fields not listed are 0. Remove '_ = ...' |
| E0382 | '{}' has no field '{}'. Use one of its fields: {} |
| E0383 | '{}' is given twice in this {} literal. Remove one |
| E0384 | A string is a [u8; {}] array, but the field '{}' is {}. Change the field to [u8; {}] |
| E0385 | The field '{}' is {}: expected {} bytes, found {}. Write a string of {} characters |
| E0386 | The field '{}' is {}: expected {} values, found an array of {}. Return an array of {} values |
| E0387 | The field '{}' is {}, so its value is a list or an array from a const fn. Write [ ... ] with {} values |
| E0388 | The field '{}' is {}: expected {} values, found {}. Write {} values |
| E0389 | A struct literal is only the initial value of a global or of data: structs are never copied, so here it would be stores at run time. Assign the fields one by one, e.g. '{}' |
| E0390 | '.{}' of an address is one byte, a u8, but this value is {}. Use a [u8; n] table, or the whole address |
| E0391 | An address in an initial value is filled in when the program is placed, so it can only be used alone, plus or minus a constant, or as .lo / .hi. Assign other values at the start of main |
| E0392 | '{}' is in {}, which is {} as {}. They are never loaded together, so the address would point at the wrong memory. Take the address in resident code, or put one of them in another area |
| E0393 | 'ptr' needs the type it points to. Write e.g. 'ptr u8' |
| E0394 | Unknown type '{}'. Check the spelling, or declare a struct of that name |
| E0395 | '{}' is not a type. Use a number type, bool, ptr, an array or a struct |
| E0396 | A pointer must point to a number, bool, pointer or struct. Use the array's element type: ptr u8 |
| E0397 | Array elements must be numbers, bool, pointers or structs. Use one array per row, or a longer array |
| E0398 | The length '_' is taken from a list or string initial value, a list built with 'for' or a const fn's array, so it works only on a global var or data with one, as in 'data t: [u8; _] = [1, 2, 3]'. Write the length here |
| E0399 | Array length must be known at compile time. Use a number or a constant |
| E0400 | An array of {} has at most 256 elements. Only a global var or data of u8 or i8 may be longer (spec 3.2), and it is used through a pointer. Split it into arrays of at most 256 |
| E0401 | Array length must be 1 to 256, not {}. Use a length in that range |
| E0402 | An array of {} has at most 65536 elements, all of memory, not {}. Use a smaller length |
| E0403 | '{}' is a built-in encoding, so the prefix {}"..." would have two meanings. Rename the encoding |
| E0404 | 'default encoding' sets the encoding of the whole program's text, so it goes in the main file; '{}' is a module. Move the line to the main file, or write the prefix on each literal ({}"...") |
| E0405 | The program has one 'default encoding' line, at line {}. Remove one |
| E0406 | The {} has no default encoding: its text is tile numbers, which each game chooses (spec 2.1). Write a 'default encoding' line in the main file, or write an encoding's prefix before the quote |
| E0407 | '{}' is private to the module {}; only code in {} can use it. Remove 'private' there |
| E0408 | Unknown encoding '{}': the module {} declares no encodings. Check the module name, or declare it in {} |
| E0409 | '{}' is a {}, not an encoding. Use an encoding's name before the quote |
| E0410 | The 'ascii' encoding is not supported yet. Use one of: {}, or declare an encoding |
| E0411 | Unknown encoding '{}'. Use one of: {} |
| E0412 | The byte of {} in the encoding '{}' uses '{}' itself. Write the byte as a number |
| E0413 | The byte of {} in the encoding '{}' uses the encoding '{}', which needs '{}'. Write the byte as a number |
| E0414 | The encoding '{}' is based on itself, through '{}'. Change the base of one of them, or remove it |
| E0415 | An encoding's byte must be known at compile time. Use a number or a constant |
| E0416 | {} is not a byte; an encoding gives each character one byte, $00 to $FF. Use a value in that range |
| E0417 | The range {} has {} characters, but an encoding has 256 bytes. Split the range |
| E0418 | The range {} has {} characters, so from ${} its bytes pass $FF. Start it at ${} or lower, or split the range |
| E0419 | {} is listed twice in the encoding '{}', also at line {}. Remove one |
| E0420 | The byte of {} in the encoding '{}' uses a character without a prefix, which is in the default encoding '{}', and that needs this byte. Write the byte as a number, or write a prefix before the quote |
| E0421 | A string can only be the value of data or a global array. Declare it as data, e.g. 'data HI = "HI"', and pass addr(HI), len(HI) |
| E0422 | An array literal can only be used to initialize a global array. Declare the list as data, and read it from there |
| E0423 | '{}' is a const fn; Call it with () |
| E0424 | '{}' is a function; Call it with () |
| E0425 | '{}' is a struct type, not a value. Use sizeof({}) for its size, or a variable of the type |
| E0426 | A pointer to a struct cannot be indexed: p[i] would need a multiply by the struct size. Move the pointer instead: p = p + sizeof({}) |
| E0427 | Index {} is too large: p[i] reaches 256 bytes, which is 128 {} values. Move the pointer forward first: p + 256 |
| E0428 | Only arrays and pointers can be indexed. Use .lo or .hi for a byte of a 16-bit value |
| E0429 | '{}' has {} elements, too many for a u8 index. Read it through a pointer: addr({}) |
| E0430 | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0431 | Unknown member '.{}'. Use .lo or .hi, or a field of a struct |
| E0432 | .{} needs a number; Convert the pointer first: (p as u16).{} |
| E0433 | .{} needs a 16-bit value, not {}. Remove '.{}': a {} is one byte already |
| E0434 | Cannot convert to {}. Convert to a number, bool or pointer type |
| E0435 | Numbers cannot be converted to bool; Compare instead, e.g. 'x != 0' |
| E0436 | Cannot convert {} to {}; only u16 and pointers convert to a pointer. Convert to u16 first |
| E0437 | Cannot convert {} to {}; a pointer converts only to u16 or another pointer. Convert to u16 first, then take .lo or .hi |
| E0438 | Cannot convert {} to {}. Convert one element or field of it instead |
| E0439 | '!' needs a bool; Use '~' to flip bits |
| E0440 | Unary '{}' needs a number. Use '!' to negate a bool |
| E0441 | '~' needs a number; Use '!' for bool |
| E0442 | A struct is not a number; Use one of its fields, e.g. s.x {} 1 |
| E0443 | '{}' needs bool values; Use '{}' for bits |
| E0444 | Structs cannot be compared; Compare their fields, e.g. a.x == b.x |
| E0445 | Cannot compare {} with {}; Convert one side with 'as' |
| E0446 | bool values can only be compared with == and !=. Use one of those |
| E0447 | Only numbers can be shifted. Convert the value to a number with 'as' |
| E0448 | '{}' only works on constants. Use a library function at run time (mul8, div8, ...), or shifts for powers of two |
| E0449 | Division by zero. Check the divisor |
| E0450 | '{}' needs numbers. Use '&&', '\|\|' and '!' for bool values |
| E0451 | '{}' does not work on pointers. Convert to u16 first: (p as u16) |
| E0452 | Two pointers cannot be added. Convert them to u16 first: (p as u16) |
| E0453 | Cannot subtract {} from {}; Convert one side with 'as' |
| E0454 | A pointer cannot be subtracted from a number. Convert the pointer with 'as u16' |
| E0455 | A number before a pointer is not pointer arithmetic. Write '{} + {}' to move the pointer, or convert the pointer with 'as u16' for a number |
| E0456 | A pointer moves by an unsigned number; Use '-' to move back |
| E0457 | A pointer moves by a u8 or u16, not {}. Convert the offset with 'as u16' |
| E0458 | The shift count must be a constant. Use shl8/shr8 for a variable count |
| E0459 | Shift count must be 0 to {}. Use a count in that range |
| E0460 | addr({}) is in {}, which is {} as {}. They are never loaded together, so the address would point at the wrong code. Take the address in resident code, or put one of them in another area |
| E0461 | '{}' is inline: it is copied into each caller and has no address of its own. Remove 'inline' |
| E0462 | '{}' takes '{}' in memory, which a call through an address cannot set. Pass it in a register ({}: {} using A) |
| E0463 | '{}' is reached through a pointer, so it has no fixed address. addr() works on fields of struct variables. Add the field's offset to the pointer: p + offset(T.field) |
| E0464 | '{}' is in an array of structs, which is stored as one table per field, so the record has no address. addr() works on fields of struct variables. Declare the array 'linear' to keep each record in one piece |
| E0465 | '{}' has a variable index, so its address is not known at compile time. Use a constant index, or add the record's offset to the array's address |
| E0466 | len() takes one array. Write len(name) |
| E0467 | len() needs an array. Use sizeof() for the size of a type |
| E0468 | len() needs an array. Use sizeof() for the size of a type |
| E0469 | include_bytes() can only be the value of data or a global array. Declare data with it: data name = include_bytes("file.bin") |
| E0470 | addr() takes the name of a variable, array or data, or a field of a struct variable. Write addr(name) |
| E0471 | addr({}) is known only when the program is placed, so it cannot be part of a constant. Use it in a var, data or code |
| E0472 | '{}' is a constant, which has no address. Use data for a value in memory |
| E0473 | '{}' lives in a register and has no address. Remove 'using' to keep it in memory |
| E0474 | '{}' is stored as one table per field, so there is no record to point to. Declare it 'linear var' to store whole records |
| E0475 | sizeof() takes one type name. Write e.g. sizeof(Enemy) |
| E0476 | '{}' is not a function. Check the spelling, or declare it |
| E0477 | '{}' is not a function. Remove the () |
| E0478 | '{}' is an interrupt fn, which only the CPU or another interrupt fn calls. Install its address in the interrupt vector, or call it from an interrupt fn |
| E0479 | '{}' takes {} argument(s), not {}. Pass {}: {}({}) |
| E0480 | '{}' takes '{}' in {}, which holds the loop variable. Remove 'using {}' from the loop |
| E0481 | '{}' takes a fixed input in {}, which holds the loop variable. Remove 'using {}' from the loop |
| E0482 | '{}' calls the inline function '{}', which is copied into it and uses '{}', {} of {}. {} and {} are {}, never loaded together, and share their memory. Keep shared state in a resident module or the main file |
| E0483 | '{}' calls the inline function '{}', which is copied into it and takes addr({}). {} and {} are {}, never loaded together, so the address would point at the wrong code. Take the address in resident code |
| E0484 | '{}' calls the inline function '{}', which is copied into it and calls '{}'. {} and {} are {}, so they are never loaded together. Call between them from resident code |
| E0485 | '{}' calls '{}', but the modules {} and {} are {}, and only one bank is selected at a time. Put both modules in the same bank, or call between them from resident code |
| E0486 | '{}' calls '{}', but the modules {} and {} are both in the overlay area '{}', so they are never loaded together. Call between them from resident code, or put one of them in another area |
| E0487 | 'implements' puts a jump table in an overlay's file, but '{}' is not placed in an overlay area. Place it with 'import {} @ area implements {}'; a resident program offers entries with 'export f, g @ address' |
| E0488 | '{}' is named twice after 'implements'. Remove one |
| E0489 | '{}' is not a module the main file imports; 'implements' names interface modules. Add 'import {}' to the main file |
| E0490 | '{}' is placed in the overlay area '{}'; an interface must be resident. Remove '@ {}' from its import |
| E0491 | {} and {} both implement {} in bank {} of the bank area '{}', so their tables would be on the same bytes. Put them in different banks |
| E0492 | The tables of {} and {} overlap in {}: '{}.{}' at {} and an entry of {} at {}. Move the routines of one interface so that each one's 3-byte jmp has its own addresses |
| E0493 | '{}.{}' has no function in {}. Write 'fn {}({}){}' in {} |
| E0494 | '{}' does not match '{}.{}': it is 'fn {}({}){}', the interface says 'fn {}({}){}'. Change the function to match |
| E0495 | '{}.{}' is data {} provides. Declare '{} = ...' in {} |
| E0496 | '{}' does not match '{}.{}'. Declare it as '{} = ...' |
| E0497 | '{}' has no routines at a fixed address to implement. Remove it from the 'implements' list, or declare its entries as 'fn name() @ address' |
| E0498 | '{}.{}' at ${} overlaps the entry before it: each entry of the table is a 3-byte jmp. Move it to ${} or later in {} |
| E0499 | '{}.{}' at ${} is outside the overlay area '{}' {}, where {}'s jmp to it would go. Move the routine into the area in {} |
| E0500 | '{}.{}' has fixed inputs, which a function of {} cannot receive. Declare them as parameters in registers |
| E0501 | '{}.{}' at {} is outside the overlay area '{}' {}, so {} cannot provide it. Move the variable into the area in {}, or remove 'volatile' if it is not data of the overlay |
| E0502 | Only global variables and data can be aligned: a local's memory is shared with other functions' (spec 8.1). Move the variable out of the function |
| E0503 | The alignment must be known at compile time. Use a number or a constant, as in '@ align(256)' |
| E0504 | The alignment must be a power of two from 2 to 32768, not {}. Use one such as 64, 256 or 2048 |
| E0505 | Only global variables can have a fixed address. Move the variable out of the function |
| E0506 | '{}' is a {} of the main file and a {} of this module (line {}), so '@ {}' would be ambiguous. Rename the {} |
| E0507 | '{}' is a variable, but the chr area '{}' is ROM the PPU reads, so it holds only tile data. Declare it with 'data' |
| E0508 | The offset must be known at compile time. Use a number or a constant |
| E0509 | '{}' ({} bytes) at offset ${} does not fit in '{}' ({}, {} bytes). Use an offset up to ${} |
| E0510 | The address must be known at compile time. Use a number or a constant |
| E0511 | Address ${} is outside memory. Use an address up to $FFFF, less the variable's size |
| E0512 | '{}' is a built-in type; Choose another name |
| E0513 | Struct '{}' contains itself, so its size would be endless. Use a pointer: ptr {} |
| E0514 | Struct '{}' has no fields. Add at least one field |
| E0515 | Field '{}' is declared twice in '{}' (first at {}). Rename one of them |
| E0516 | A field that is an array of structs is not supported yet. Use an array of structs outside the struct, or a pointer |
| E0517 | A field offset must be known at compile time. Use a number or a constant |
| E0518 | Field offset {} is outside memory. Use an offset from 0 to $FFFF |
| E0519 | Field '{}' (offset {}, {} byte(s)) overlaps field '{}' (offset {}, {} byte(s)). Move one with '@ offset' |
| E0520 | Struct '{}' is {} bytes, more than memory. Make its fields smaller |
| E0521 | '_' is padding in struct '{}': it takes space but has no name, so it cannot be read or written. Give the field a name to use it |
| E0522 | Struct '{}' has no field '{}'. Use one of its fields: {} |
| E0523 | '{}' is at offset {} of the struct; through a pointer, (p),y reaches offsets 0 to 255. Move the pointer to the field first: p + offset(T.field) |
| E0524 | An array field in an array of structs needs a constant index, since a variable one would need a multiply. Declare the array 'linear' and step through it with a pointer |
| E0525 | An array field in an array of structs needs a constant index, since the record's offset is already in the index register. Use a pointer to step through the array |
| E0526 | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0527 | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0528 | '{}' reaches offset {} of the struct; through a pointer, (p),y reaches offsets 0 to 255. Move the pointer to the field first: p + offset(T.field) |
| E0529 | Index {} is past the end of '{}' (length {}). Use an index below {} |
| E0530 | '{}' is {} bytes, more than the 256 an 8-bit offset reaches, so it cannot be indexed with a variable. Use a pointer to step through it: p = p + sizeof({}) |
| E0531 | '{}' has records of {} bytes, and a variable index into a linear array needs 1, 2, 4 or 8. Add '_' fields to {} to make it {} bytes (e.g. _: [u8; {}]), or declare the array 'indexed var {}' to use a table of {} bytes |
| E0532 | offset() takes a struct type and one of its fields. Write e.g. offset(Enemy.hp) |
| E0533 | '{}' is not a struct type. Use offset() with a struct type and one of its fields, e.g. offset(Enemy.hp) |
| E0534 | '{}' is not a struct, so it has no field '{}'. Remove '.{}' |
| E0535 | Struct '{}' has no field '{}'. Use one of its fields: {} |
| E0536 | {} does not fit in 16 bits. Use a value from -32768 to 65535 |
| E0537 | Cannot combine {} and {}. Convert one side with 'as' |
| E0538 | Cannot mix signed and unsigned ({} and {}); Convert one side with 'as' |
| E0539 | This function call does not return a value. Call it as a statement on its own |
| E0540 | A struct cannot be used as a value, since structs are never copied. Use one of its fields, or a pointer: addr(...) gives a ptr {} |
| E0541 | Expected bool, found a number. Write true or false, or compare, as in 'x != 0' |
| E0542 | Expected {}, found a number. Use a {} here |
| E0543 | '~' gives {} here, a pattern wider than {}: the value before '~' has bits above {}. Use a value that fits in {} before '~' |
| E0544 | {} does not fit in {} ({} to {}). Use a value in that range, or a wider type |
| E0545 | Expected {}, found {}. Convert with 'as {}' |
| E0546 | Expected {}, found {}. Convert with 'as u16' first, then 'as {}' |
| E0547 | Expected {}, found {}. Convert with 'as u16' first, then take .lo or .hi |
| E0548 | Expected {}, found {}. Convert with 'as u16' first, then 'as {}' |
| E0549 | Expected {}, found {}. Convert with 'as {}' |
| E0550 | Expected bool, found {}. Compare instead, as in 'x != 0' |
| E0551 | Expected {}, found bool. Write 1 for true, 0 for false |
| E0552 | Expected {}, found bool. Convert with '{}' (0 or 1), or use 'if' to choose another number |
| E0553 | Expected {}, found {}: '{}' is a whole array, which is never a value. Use one element, as in {}[0], or addr({}) for its address |
| E0554 | Expected {}, found {}, a whole array, which is never a value. Use one element of it, or its address with addr() |
| E0555 | Expected {}, found {}, which does not convert to {}. Use a {} here |
| E0556 | {}. Declare '{}' as a pointer: 'const {}: {} = ${}' |
| E0557 | This constant expression goes outside the signed 64-bit range of constant arithmetic (-9223372036854775808 to 9223372036854775807). Use smaller values |
| E0558 | '{}' is called by another interrupt fn (so it is compiled as a part, ending with rts) and its address is also used to install it (which needs rti). Use it one way, or write a second interrupt fn for the other |
| E0559 | '{}' has {}, so it can only be called as a part of another interrupt fn. An interrupt handler takes no parameters and returns no value: the CPU calls it, not your code. Remove them, or call it only from an interrupt fn |
| E0560 | '{}' (called from {}) and '{}' (called from {}) both use '{}', a private variable of its module. An interrupt could change it while the other is using it. Call functions of this module from only main or only one interrupt handler |
| E0561 | Recursion is not allowed: {}. Use a loop instead, with an array as the stack if needed |
| E0562 | The {} has no cartridges. Remove the build's "cartridge" |
| E0564 | The {} has no board '{}'. Use one of: {} |
| E0565 | The board '{}' has no option '{}'. Remove the build's "options" |
| E0566 | The build chooses one {}, and its options name {}. Remove '{}' |
| E0567 | The range ${}..=${} is outside memory ($0000-$FFFF). Use addresses in that range |
| E0568 | The range starts at ${} and ends at ${}, before its start. Write the lower address first |
| E0569 | A '{}' area is part of a cartridge board, which the {} does not have. Remove the range |
| E0570 | No program area is left: the reserved ranges cover all of the board '{}'s ROM for the program, {}. Leave room for the program |
| E0571 | No program area is left: the reserved and region ranges cover all of ${}-${}. Leave room for the program |
| E0572 | No RAM is left for variables: the build's ranges cover all of {}. Leave room for the variables |
| E0573 | The board '{}' has no banks. Remove the range, or name a board with banks, such as "uxrom" |
| E0574 | The board '{}' switches banks at {}, not at {}. Write '${}..=${} bank {}' |
| E0575 | The board '{}' has one bank area at {}, and the map already declares it as '{}'. Remove the range |
| E0576 | The area '{}' is declared twice. Give each area its own name |
| E0577 | The board '{}' {}. {} |
| E0578 | A chr area lies in the PPU's pattern tables, $0000-$1FFF; {} does not. Use addresses in that range |
| E0579 | The board '{}' has one CHR ROM, and the map already declares it as '{}'. Remove the range, or join the two |
| E0580 | The area '{}' is declared twice. Give each area its own name |
| E0581 | A "program" range has no meaning on the {}: the board '{}' gives the code areas ({}), and the variables are in RAM, {}{}. Remove the range, or use "reserved" or "regions" to take a range out of ROM or RAM |
| E0582 | A region must lie in RAM, {}; {} does not. Use addresses in one of them |
| E0583 | A region must lie in RAM, {}; {} does not ({} repeats the RAM, and the board '{}' has no RAM elsewhere). Use addresses in that range |
| E0584 | A reserved range must lie in RAM, {}, or in the board's ROM, {}; {} does not. Use addresses in one of them |
| E0585 | A zeropage range must lie in $00-$FF; {} does not. Use addresses below $100 |
| E0586 | The region '{}' is declared twice. Give each region its own name |
| E0587 | The overlay area '{}' is declared twice. Give each area its own name |
| E0588 | {} ({}) overlaps {} ({}, line {}). Ranges may not overlap, except volatile ones. Move one of them |
| E0589 | This file is in the folder for the {} platform ({}); this program is compiled for {}. Use --target {} for it, or a main file outside {}/ |
| E0590 | Only the program's main file places modules in overlay areas, since the areas belong to the whole program. Import '{}' plainly here and write 'import {} @ {}' in the main file |
| E0591 | Only the program's main file can set the parameters of '{}', since a module is loaded once. Import it plainly here and set {} in the main file |
| E0592 | '{}' is this file, the program's main file, which cannot be imported. Remove this import |
| E0593 | '{}' is the program's main file, which cannot be imported. Move what {} needs from it into a module that both import |
| E0594 | The module file is named {}; Write 'import {}' |
| E0595 | '{}' is both a library module ({}) and your file {}. Rename your file, e.g. to my_{}, and import it by its new name |
| E0596 | '{}' is a module for the {} platform; this program is compiled for {}. Remove the import, or use a module for {} |
| E0597 | '{}' is a module for the {} platform ({}); this program is compiled for {}. Add {}/{}, or remove the import |
| E0598 | Cannot find module '{}': there is no {} in the library ({}) or in {}. Check the spelling, or put {} next to the importing file |
| E0599 | A character literal holds exactly one character; Use "..." for a string |
| E0600 | Unterminated block comment. Add '*/' where the comment ends |
| E0601 | Grousy has no '0x'. Write hex numbers with '$', as in ${} |
| E0602 | The real number {} is too large. Use a value below 1.7e308 |
| E0603 | Number has no digits. Write digits after '$' or '0b', e.g. $FF or 0b1010 |
| E0604 | Invalid digit '{}' in number {}. Use 0-9 in a decimal number, 0-9 and A-F after '$', 0 and 1 after '0b' |
| E0605 | Number is too large. Use a value up to $7FFFFFFFFFFFFFFF (9223372036854775807) |
| E0606 | Grousy has no '{}{}'. Write '{} {} 1' |
| E0607 | Grousy has no '{}{}'. Write '{} 1' instead |
| E0608 | Unexpected character '{}'. Remove it, or put it in a string or a comment |
| E0609 | String is not closed with '"'. Add '"' at its end, on the same line |
| E0610 | Character literal is not closed with '''. Add ''' after the character |
| E0611 | The character U+{} has no code in any encoding. Write the byte it stands for as \$NN |
| E0612 | Unknown escape '\{}'. Use \0, \n, \\, \", \' or \$NN for a byte |
| E0613 | This is nested more than {} deep (brackets, operators in a row, blocks or types). Split it with a constant, a variable or a function |
| E0614 | Expected {}, found '{}', which is a keyword. Use another name |
| E0615 | Expected {}, found {} |
| E0616 | A line cannot start with '{}': the line break before it ends the expression. Move '{}' to the end of the line before, where the expression then continues |
| E0617 | Expected end of statement, found {}. Put each statement on its own line, or separate them with ';' |
| E0618 | '{}' is imported twice. Remove one of the imports |
| E0619 | 'private' goes before a declaration (const, var, data, struct or fn); found {}. Write it at the start of the declaration it hides |
| E0621 | 'module' must be the first line of the file, before the imports. Move it there |
| E0623 | 'inline' goes before 'fn', e.g. 'inline fn wait_frame() { ... }'; found {}. Write 'inline fn' or remove 'inline' |
| E0624 | An inline function needs a body; '@ $addr' declares a routine that is already there. Remove 'inline' or the address |
| E0625 | An interrupt handler in assembly is an 'asm fn' that saves what it changes and ends with rti; 'interrupt' is for handlers in Grousy. Remove 'interrupt' |
| E0626 | 'interrupt' goes before 'fn', e.g. 'interrupt fn raster() { ... }'; found {}. Write 'interrupt fn' or remove 'interrupt' |
| E0627 | An interrupt handler needs a body; '@ $addr' declares a routine that is already there. Remove 'interrupt' or the address |
| E0628 | An asm block must be inside a function. Use 'asm fn name() { ... }' for a whole function in assembly |
| E0629 | Expected 'const', 'var', 'data', 'struct' or 'fn', found {}. Check that statements are inside a function, and that each '{' has its '}' |
| E0630 | 'noinit' goes before 'var', e.g. 'noinit var buffer: [u8; 256]'; found {}. Write 'noinit var' or remove 'noinit' |
| E0631 | 'volatile' goes before 'var', e.g. 'volatile var flags: u8 @ $C000'; found {}. Write 'volatile var' or remove 'volatile' |
| E0632 | 'noinit' is for variables; data is never zeroed. Remove 'noinit' |
| E0633 | 'noinit' is written twice. Remove one |
| E0634 | 'volatile' is for variables; data is read-only, so nothing changes it. Remove 'volatile' |
| E0635 | 'volatile' is written twice. Remove one |
| E0636 | 'export' lists functions declared elsewhere, so it is not followed by 'fn'. Remove 'fn' here and declare the function on its own: 'export {}' and 'fn {}() { }' |
| E0637 | A program has one export table. Write all its functions on the 'export' line with the '@' |
| E0643 | Struct '{}' is not closed with '}'. Add '}' after its last field |
| E0644 | A struct field's '@' is its offset from the start of the struct, so it cannot be aligned. Write the offset, as in '@ 2' |
| E0645 | Expected ',' or a line break after the field, found {}. Separate the fields with ',' or a line break |
| E0646 | Encoding '{}' is not closed with '}'. Add '}' after its last line |
| E0647 | A range of characters includes its last one. Write '..=', as in 'a'..='z' |
| E0648 | The range '{}'..='{}' goes down. Write the lower character first: '{}'..='{}' |
| E0649 | Expected ',' or a line break after the byte, found {}. Separate the lines with ',' or a line break |
| E0650 | An encoding lists characters, not bytes of another encoding. Remove '{}' before the quote |
| E0651 | '\0' and '\$NN' are bytes, not characters, so an encoding has no code to give them. Write a character, such as 'A' or '\n' |
| E0652 | 'indexed' replaces 'linear': it stores records the same way. Write 'indexed var', not 'indexed linear var' |
| E0653 | 'indexed' is for arrays of structs, which cannot be data. Write 'indexed var list: [Enemy; 8]' |
| E0654 | 'indexed' replaces 'linear': it stores records the same way. Write 'indexed var', not 'linear indexed var' |
| E0655 | 'linear' goes before 'var' or 'data', e.g. 'linear var list: [Enemy; 8]'; found {}. Write 'linear var' or remove 'linear' |
| E0656 | Data is read-only and lives in the program; '@ zp' is for variables. Remove '@ zp', or make it a var |
| E0657 | '@' takes one location (an address, a region, 'zp' or 'align(n)'), and this has two. Remove 'align(n)', or the other location |
| E0658 | A const fn runs at compile time and has no address. Remove '@' and the address, and give it a body |
| E0659 | A const fn runs at compile time, so it has no registers to keep. Remove 'keeps' |
| E0660 | '{}' is a 6502 instruction, so an asm line cannot call a generator of that name. Use another name |
| E0661 | Expected a parameter 'name: type', or a fixed input such as 'true using carry'; found {}. Write the parameter as 'name: type' |
| E0662 | For a routine at a fixed address, 'keeps' comes after the address. Write fn {}(...) @ $addr keeps {} |
| E0663 | An asm fn at a fixed address is not supported yet. Remove 'asm' and the body to declare a routine that is already there, or remove the address |
| E0664 | A function with a body at a fixed address is not supported yet. Without a body, it declares a routine that is already there. Remove the address or the body |
| E0665 | Unknown register or flag '{}'. Use A, X, Y, AX, AY, XY, carry, zero, negative or overflow |
| E0666 | The struct literal '{} {' is not closed with '}'. Add '}' after its last field |
| E0667 | A struct literal gives a field its value with '=', since ':' means "has type". Write '{} = ...' |
| E0668 | Expected ',' or '}' after the value of '{}', found {}. Separate the fields with ',' or a line break |
| E0669 | Comparisons cannot be chained; Use '&&' |
| E0670 | Expected '..' or '..=', found {}. Write a range as first..last, or first..=last to include the last value |
| E0671 | A list built with 'for' has one 'for'. Write a const fn with nested loops for more |
| E0672 | A list built with 'for' has no filter. Write a const fn with a loop and an 'if' for that |
| E0673 | '[{}; {}]' is not an array in Grousy, where [T; n] is only an array type. Write repeat({}, {}) |
| E0674 | Grousy has no '*' to read through a pointer. Write '{}[0]' for the value {} points to |
| E0675 | '%' does not start a binary number. Write binary numbers as 0b{} |
| E0676 | Expected an expression, found {} |
| E0677 | Block is not closed with '}'. Add '}' where it ends |
| E0678 | 'const fn' must be declared outside functions. Move it to the top level of the file |
| E0679 | 'emit' adds assembly to the caller only in a const fn, a code generator. Write the assembly in an 'asm { }' block here, or move it into a const fn |
| E0680 | '{} {' starts a struct literal, which is a value, not a statement. Write 'asm { ... }' for assembly, or use the literal as a variable's initial value |
| E0681 | 'data' must be declared outside functions. Move it to the top level of the file |
| E0682 | A struct must be declared outside functions. Move it to the top level of the file |
| E0683 | 'private' is only for top-level declarations; names inside a function are always private to it. Remove 'private' |
| E0684 | 'data' must be declared outside functions. Move it to the top level of the file |
| E0685 | 'asm fn' must be declared outside functions. Move it to the top level of the file |
| E0686 | 'interrupt fn' must be declared outside functions. Move it to the top level of the file |
| E0687 | An assert is checked at compile time. Write it at the top level or in a const fn |
| E0688 | 'module' must be the first line of the file, outside functions. Move it there |
| E0689 | 'noinit' is for global variables; local variables are never zeroed. Remove 'noinit' |
| E0690 | 'volatile' is for global variables; nothing else can change a local variable. Remove 'volatile' |
| E0691 | 'inline fn' must be declared outside functions. Move it to the top level of the file |
| E0692 | 'match' is not closed with '}'. Add '}' after its last arm |
| E0693 | '_' matches every value, so it must be alone in its arm. Write '_ => ...' on its own |
| E0694 | A range in a match includes its end. Write 'low..=high' |
| E0695 | Expected a statement or '{ }' after '=>'. Write what the arm does, or '{ }' to do nothing |
| E0696 | Expected '..' or '..=', found {}. Write a range as first..last, or first..=last to include the last value |
| E0697 | asm block is not closed with '}'. Add '}' after its last line |
| E0698 | 'var' lines go at the start of an asm fn, before the first instruction. Move this line up |
| E0699 | 'var' is not allowed inside an asm block. Declare the variable before the block, or use 'var' lines at the start of an asm fn |
| E0700 | Labels in assembly start with '.'. Write .{}: |
| E0701 | Unknown instruction '{}'. Use a 6502 mnemonic such as lda, sta or jmp, or write a label as .name: |
| E0702 | Expected the end of the line after the instruction, found {}. Put each instruction on its own line |
| E0703 | ';' is not used in assembly. Write one instruction per line, and comments with // |
| E0704 | An immediate operand is one byte, and an address has two. Write #name.lo or #name.hi |
| E0705 | Expected x or y after ',', found '{}'. Write ',x' or ',y' |
| E0706 | Expected {} in {}, found '{}'. Write {} |
| E0707 | {the assert's text} |
| E0708 | This label() is used but never placed (generated by the call at {}). Place it in an emit with its variable's name and ':', e.g. 'emit { top: }' |
| E0709 | '{}' counts up, so it never runs. {} |
| E0710 | Branch to {} is out of range ({} bytes; a branch reaches -128 to 127). Use jmp |
| E0711 | The address {} is {}${}, outside memory. Use a smaller offset |
| E0712 | '{}' at {} overlaps the {} at {}, which must be at the start of the first program area. Give the export table an address after ${} |
| E0713 | The overlay '{}' needs {} bytes of code, data and variables, plus {} bytes of fixed data, but its area {} has {}. Make the area larger, or split the module |
| E0714 | The variables need {} bytes, but the RAM for variables, {} ({} bytes), has room for {}. Make arrays smaller, use 'data' for tables that never change (they stay in ROM), or put small variables in zero page with '@ zp' |
| E0715 | A program with 'main' starts at ${}, where the {} {} goes, but its first program area begins at ${}. Start the build's first "program" range at ${} |
| E0716 | '{}.setup' promises to keep {}, but the binary's startup code changes it. Remove {} from its 'keeps' list |
| E0717 | '{}' changes {}, which '{}' promises to keep. Change the function so that it leaves {} alone, or remove {} from the routine's 'keeps' list |
| E0718 | '{}' at {} is outside the {} area {} ({}), where its module is loaded. Fixed data of an overlay module must lie in its own area; Put data for the resident program in the main file or a resident module |
| E0719 | The {} vector (${}) must be the address of an interrupt fn or an asm fn, which return with rti. Declare it 'interrupt fn {}' |
| E0720 | '{}' selects banks on the board '{}', but the build names no board. Remove the import, or give the build "cartridge": { "board": "{}", ... } |
| E0721 | The program has no 'fn main()'. Add 'fn main() { }' |
| E0722 | A {} program is a cartridge that starts in 'main', so it cannot be a binary without one. Add 'fn main()', and remove the 'export' line |
| E0723 | 'export {}' builds a binary that plugs into {}'s jump table, which a program with 'main' does not. Write the program's own functions instead: 'export f, g @ address', or remove 'main' |
| E0724 | 'export {}' takes the entries and their addresses from {}, so the export line names nothing else. Remove the second '{}' |
| E0725 | {} does not fit in {} ({} to {}), the type of the constant '{}' in it, which sets the operation's type. Use a smaller value |
| E0726 | {} does not fit in {} ({} to {}), the type of '{}', which it is combined with. Use a smaller value |
| E0727 | The board '{}' has no default {}, so the build's options name one: {}. Write {} |
| E0728 | A cartridge has no disk to load an overlay from. Remove the range, and place modules in banks: "banks": { "{}": "${}..=${}" } and 'import m @ {}[0]' |
| E0729 | A {} program is a cartridge image, so its build in grousy.json names the board. Add {} to the build ({}) |
| E0730 | Expected ',' or ']' after this element, found {}. Write ']' to end the list |
| E0731 | '{}' (U+{}) cannot be in a name: names use A-Z, a-z, 0-9 and '_'. Write the name with these |
| E0732 | '{}' is not declared. Add 'import {}' at the top of the file to use the module {} |
| E0733 | grousy run has no model of the {}. Use an emulator to run the program |
| E0734 | {} {} |
| E0735 | '{}' is not an address and a byte. Write them as $DC00=$FF |
| E0736 | '{}': '{}' is not {}. Write $DC00=$FF or 56320=255 |
| E0737 | A binary without main cannot be run on its own. Call it from a program that loads it, and run that program |
| E0738 | '{}' is not a variable or an address. Write one, as in score, main.count, $C000-$C0FF or $C000:16 |
| E0739 | '{}' shows no bytes. Give a byte count of 1 or more |
| E0740 | '{}' ends before it starts. Write the lower address first |
| E0741 | '{}' goes past $FFFF. Give a range that ends at $FFFF or below |
| E0742 | '{}' is tile data in a chr area, at ${} in the PPU's memory, and --dump shows the CPU's memory. Check tile data in an emulator |
| E0743 | '{}' goes past $FFFF ('{}' is at ${}). Give a smaller byte count |
| E0744 | '{}': '{}' is not an address or count. Write $C000 or 49152 |
| E0745 | '{}' is not a variable of the program. Check the spelling: did you mean {}? |
| E0746 | The function '{}' has no code of its own (an inline function is copied into each caller, and a function nothing calls is left out). Measure a function that calls it |
| E0747 | There is no function '{}' in the program. {} |
| E0748 | A binary without main cannot be run on its own. Measure the function in a program that loads and calls it |
| E0749 | --no-warnings and --warnings-as-errors cannot be given together. Remove one of them |
| E0750 | --target is given more than once. Give one target |
| E0751 | No target given. Write {} |
| E0752 | Unknown target '{}'. Use {} |
| E0753 | Unknown option {}. Check the spelling |
| E0754 | {} is a second source file, and {} takes one. Remove it |
| E0755 | {} is an option of {}, not of {}. Remove it |
| E0756 | {} has no value. Give a whole number above 0 after it |
| E0757 | {} has no value. Give its value after it |
| E0758 | {} needs a whole number above 0, found '{}'. Give a number of 1 or more, in digits |
| E0759 | {} needs a whole number from 1 to {}, found '{}'. Give a number in that range, in digits |
| E0760 | Internal error ({}): {}. Report it with the program that caused it |
| E0761 | Cannot read {}: it is a folder. Give a .grousy file |
| E0762 | Cannot read {}: {}. Check the path |
| E0763 | -o {} is a folder. Give a file name in it, as in -o {} |
| E0764 | Cannot write {}: the folder {} does not exist. Create it, or give -o a path in a folder that exists |
| E0765 | {} would overwrite the source file {}. Give -o another name |
| E0766 | Two outputs would be written to {}. Give -o another name |
| E0767 | Cannot write {}: {} |
| E0768 | No source file given. Name a .grousy file |
| E0769 | No variant given. Name .grousy files, or give --code |
| E0770 | {} is empty. Write {} |
| E0771 | {} goes on after its object. Remove what follows the closing '}' |
| E0772 | {} is not valid JSON: {}. Check the JSON at this place: a missing comma, colon, quote or bracket |
| E0773 | The field '{}' is given twice in this object. Remove one of them |
| E0774 | The range is empty. Write first..=last, as in "$C000..=$CFFF" |
| E0775 | A memory range includes its last address, so it is written with '..='. Write first..=last |
| E0776 | The range goes on after its last address, at {}. Remove what follows the last address |
| E0777 | 'memory' is {}, and it must be an object from each kind of memory to its ranges. Write it as { "program": [ "$0801..=$9FFF" ] } |
| E0778 | '{}' is a kind only a platform's own map has. Use {} |
| E0779 | The memory map has no kind '{}'. Use {} |
| E0780 | '{}' is {}, and it must be an object from each name to its range. Write it as { "name": "$C000..=$CFFF" } |
| E0781 | '{}' is not a name a program can write after '@'. Use letters, digits and '_', starting with a letter or '_' |
| E0782 | '{}' is {}, and it must be a list of ranges. Write it as [ "$C000..=$CFFF" ] |
| E0783 | A range is a string, "first..=last", and this is {}. Write it in quotes, as in "$C000..=$CFFF" |
| E0784 | The project file holds {}, and it must hold an object. Write an object with 'builds' |
| E0785 | A project file has no field '{}'. Use '$schema', 'description', 'default', 'platforms', 'target', 'main', 'variants', 'output', 'warnings' or 'builds' |
| E0786 | The project file has no 'builds'. Add 'builds', an object from each build's name to its target and main file |
| E0787 | 'default' names the build '{}', which the project does not have. Use one of: {} |
| E0788 | The '$schema' address does not end in the format's version, as in 'project-{}.json'. Write the address of the project format's schema, which ends in 'project-{}.json' |
| E0789 | The project file is version {} of the format, and this compiler reads version {}. Use a compiler that reads version {}, or write the file in version {} |
| E0790 | 'builds' is {}, and it must be an object from each build's name to the build. Write it as { "c64": { "target": "c64", "main": "main.grousy" } } |
| E0791 | 'builds' is empty. Add a build, as in "c64": { "target": "c64", "main": "main.grousy" } |
| E0792 | '{}' is not a build name. Use letters, digits, '-' and '_' |
| E0793 | The build '{}' is {}, and it must be an object. Write it as { "target": "c64", "main": "main.grousy" } |
| E0794 | Unknown target '{}'. Use {} |
| E0795 | A build has no field '{}'. Use 'target', 'main', 'variants', 'memory', 'cartridge', 'startup', 'output', 'warnings' or 'description' |
| E0796 | The build '{}' has no 'target', and the project gives none at the top. Add "target" to the build or to the top of the project: one of {} |
| E0797 | The build '{}' has no 'main', and the project gives none at the top. Add "main" to the build or to the top of the project: the program's main file, relative to the project file |
| E0798 | A {} program is a cartridge image, so the build names its board. Add {} ({}) |
| E0799 | The main file '{}' does not exist ({}). Give the main file's path relative to the project file's folder |
| E0800 | The {} has no variant '{}'. Use one of: {} |
| E0801 | 'output' is the name of the build's files, without a folder or an extension, and '{}' is not. Write a name such as "game_cart" |
| E0802 | 'cartridge' is {}, and it must be an object. Write it as { "board": "uxrom", "options": [ "vertical" ] } |
| E0803 | 'options' is {}, and it must be a list of the board's options. Write it as [ "vertical" ] |
| E0804 | 'cartridge' has no field '{}'. Use 'board' or 'options' |
| E0805 | 'cartridge' has no 'board'. Add "board": the name of the cartridge's board |
| E0806 | 'warnings' is '{}'. Use "report", "off" or "errors" |
| E0807 | '{}' is one line, and this one has a line break. Write it on one line |
| E0808 | {} is {}, and it must be a string. Write it in quotes |
| E0811 | -o names one program's file, and a project names its builds' files. Give the build an "output" in the project file |
| E0813 | The project has no build '{}'. Use one of: {} |
| E0814 | The project has no build{} for the {}. Use one of: {} |
| E0815 | grousy run builds one program, and more than one build is named. Name one build after the project file |
| E0816 | The project has {} builds and no 'default'. Name one after the project file: {} |
| E0817 | {} is the main file of {} in {}, and none is for the {}. Use one of: {}, or add a build for the {} |
| E0818 | {} is the main file of {} builds in {}: {}. Name one: grousy {} <build> |
| E0819 | The build is {}, and it must be an object. Write it as { "memory": { ... } } |
| E0820 | A build given with its source has no field '{}'. Use 'memory', 'cartridge' or 'startup' |
| E0821 | The memory map is given in the project file now, not in a memory block. {} |
| E0822 | The target is given in the project file now, not with 'default target'. {} |
| E0823 | {} has a comma after its last field or item, and JSON allows none there. Remove the comma |
| E0824 | The builds '{}' and '{}' would write the same interface module, {}.grousy, next to their main file {}. Give the binary a main file for each target |
| E0825 | The builds '{}' and '{}' differ only in case, and would share one folder on Windows and macOS. Rename one of them |
| E0826 | platform.json holds {}, and it must hold an object. Write an object with the platform's fields |
| E0827 | platform.json has no field '{}'. Use {} |
| E0828 | platform.json has no '{}'. Add "{}", which every platform gives |
| E0829 | '{}' is {}, and it must be true or false. Write true or false |
| E0830 | '{}' is an address, a string of one number from 0 to $FFFF, and this is {}. Write it as "$0801" or "2049" |
| E0831 | A range in platform.json is a string of two addresses, "first..=last", and this is {}. Write it as "$C000..=$CFFF" or "49152..=53247" |
| E0832 | Unknown {} '{}'. Use {} |
| E0833 | '{}' is not a platform name. Use a lowercase letter, then lowercase letters, digits, '_' and '-' |
| E0834 | A platform's map has no kind '{}'. Use {} |
| E0835 | '$schema' names {}, and this compiler reads version {}. Write "https://grousy.dev/schema/platform-{}.json" |
| E0837 | A byte is a string of one number from 0 to 255, and this is {}. Write it as "$0B", "11" or "0b1011" |
| E0838 | The map has neither 'program' nor 'ram': the compiler has nowhere to put the variables. Add "program": [ "first..=last" ], from the load address |
| E0839 | The header has no field '{}'. Use 'name' or 'bytes' |
| E0840 | '{}' has no field '{}'. Use 'writer' or 'extension' |
| E0841 | '{}' has no field '{}'. Use {} |
| E0842 | '{}' names its writer and its extension. Write "{}": { "writer": "prg", "extension": ".prg" } |
| E0843 | The platform is named '{}', and its package's folder '{}'. Write "name": "{}", or rename the folder |
| E0844 | 'program' is one range that starts at the load address, ${}. Write "program": [ "${}..=last" ] |
| E0845 | The range "{}" ends before it starts. Write the lower address first |
| E0846 | '{}' is {}, and it must be {}. Write {} there |
| E0847 | A label format holds {}, and it must hold an object. Write an object with 'extension' and 'line' |
| E0848 | A label format has no field '{}'. Use 'extension', 'files', 'header', 'line', 'places' or 'replace' |
| E0849 | '{}' is {}, and it must be {}. Write {} there |
| E0850 | A label format gives its 'line', and its 'extension' or its 'files'. Add "extension": ".lbl" and "line": "{addr:X4} {name}" |
| E0851 | '{}' has {}, which is not one of its fields. Use {}, with :X4 or :x4 for hex digits |
| E0852 | 'platforms' is {}, and it must be a list of package folders. Write it as [ "vendor/f256" ] |
| E0853 | The package folder '{}' has no platform.json ({}). Give the package's folder, relative to the project file's |
| E0854 | The package in '{}' is named '{}', a platform that ships with Grousy. Rename the package, and give its platform.json "name" the folder's new name |
| E0855 | grousy platform takes 'list', 'install <folder or .zip>', 'uninstall <name>' or 'verify [name]'. Write grousy platform list to see the installed platforms |
| E0856 | '{}' holds no platform.json. Name a platform package: a folder or a .zip with platform.json |
| E0857 | '{}' is a platform that ships with Grousy. Rename the package: a changed copy of a built-in platform is a package of its own name |
| E0858 | The package {} has errors in its modules, so it was not installed. Change the modules so that they check, then install the package again |
| E0859 | '{}' ships with Grousy, and cannot be uninstalled. Remove only packages that grousy platform list shows as installed |
| E0860 | No platform '{}' is installed. Write grousy platform list to see the installed platforms |
| E0861 | The {} has no label format '{}'. Use {} |
| E0862 | A list of bytes in '{}' goes at an address, and "{}" is a range. Write "${}" for the list, or one byte for the range |
| E0863 | A place in '{}' is an address or a range, and this is "{}". Write it as "$0400" or "$0400..=$07E7" |
| E0865 | The characters from screen code {} go past $FF: {} from ${}. Remove the last {} |
| E0866 | 'run.screen' gives the screen's address (or a pointer to it), its columns and its rows. Add "address", "columns" and "rows" |
| E0867 | 'run.screen.rowAddresses' has {} addresses, and the screen {} rows. Write an address for each row |
| E0868 | '{}' is a whole number from {} to {}, and this is {}. Write a number from {} to {} |
| E0869 | 'run.console' prints to the text screen, and 'run' has no 'screen'. Add "screen" to 'run' |
| E0870 | 'run.console' gives code ${} twice. Remove one of them |
| E0871 | 'run.console.window' gives its right edge twice, as 'right' and as 'width'. Remove one of them |
| E0872 | 'run.console' gives the cursor's bytes and the blank screen code. Add "cursor" and "blank" |
| E0873 | The screen codes for "{}" go past $FF: {} from ${}. Write a lower first screen code, or a shorter range |
| E0874 | '{}' needs '{}'. Add "{}" |
| E0875 | The routine '{}' at ${} prints to the text console, and 'run' has no 'console'. Add "console" to 'run' |
| E0876 | {} Replace the plug-in with one built for this compiler that uses only {} |
| E0877 | Unknown {} '{}'. Use {} |
| E0878 | Unknown {}.routine '{}'. Use {} |
| E0879 | 'plugin' names a DLL in the package's folder, and '{}' is not a DLL's file name. Write the file's name alone, such as "vic20.dll" |
| E0881 | Unknown {} '{}'. Remove 'run.devices', or name the plug-in that provides it in 'plugin' |
| E0882 | '{}' is not a board name. Use a lowercase letter, then lowercase letters, digits, '_' and '-' |
| E0883 | The board '{}' has no 'rom': the compiler has nowhere to put the program. Add "rom": [ "first..=last" ], the ROM the program fills |
| E0884 | '{}' has no field '{}'. Use {} |
| E0885 | '{}.banks' gives the bank window and the most banks an image may have. Add "area" and "max" |
| E0886 | '{}.eachBank' gives bytes at the end of every bank, and the board has no 'banks'. Remove "eachBank", or add "banks" |
| E0887 | The board has two options named '{}', and a build names an option alone. Rename one of them |
| E0888 | '{}.required' names the group '{}', which the board's options do not have. Remove it, or add the group to "options" |
| E0889 | '{}.file' names a writer and its extension together, or neither for the platform's. Add the one that is missing |
| E0890 | A build's map has no kind '{}'. Use {} |
| E0891 | A fix is a sentence that starts with a verb such as Use, Remove or Write, and "{}" does not. Start the fix with one of the verbs of the guide's chapter on platform packages |
| E0892 | Each entry of '{}' names a map kind or an import, with the reason and the fix its message gives. Write { "kind": "chr", "reason": "...", "fix": "..." } |
| E0893 | The board '{}' {}. {} |
| E0894 | '{}.eachBank' gives how many bytes at the end of every bank the compiler fills. Add "last": 16, or the board's count |
| E0895 | A variant cannot change '{}'. Use 'title', 'base', 'parameters' or a field of the description but {} |
| E0896 | '{}' is the group '{}''s first variant, the default variant, which is the description as written and changes nothing. Remove its fields but 'title', or put a variant with no changes first |
| E0897 | The variants '{}' and '{}' both change '{}', and a build may choose both, from the groups '{}' and '{}'. Move the field into one group, or make the two variants change different fields |
| E0898 | The package has no module '{}' ({}){}. Use a module of the package, a .grousy file beside platform.json{} |
| E0899 | The module '{}' has no parameter '{}'. Declare it in the module's header, 'module {}({}: u8 = ...)' |
| E0900 | '{}' is {}, and a module parameter's value is a whole number or true or false. Write a number such as 65, or true or false |
| E0901 | '{}.{}' is set by the build's variant '{}', so an import cannot set it. Remove the argument, or name another variant in the build's "variants" |
| E0902 | The variants '{}' and '{}' are both of the group '{}', and a build names one variant of each group. Remove '{}' or '{}' |
| E0903 | Two variants are named '{}', and a build names a variant alone. Rename one of them |
| E0904 | 'variants' is {}, and it must be a list of the target's variants. Write it as [ "8k", "ntsc" ] |
| E0905 | The {} has no variants, so a build names none. Remove "variants" |
| E0906 | The package '{}' extends itself. Remove "extends", or name the platform whose library this package adds to |
| E0907 | The package {} extends '{}', which is not installed. Install {} first, then {} |
| E0908 | The package {} extends '{}', which leads back to {} through the packages it extends. Remove "extends" from one of them |
| E0909 | The installed package {} extends '{}', so {} stays installed while {} is. Remove {} first, with grousy platform uninstall {} |
| E0910 | The package {} extends '{}', which is neither installed nor one of the project's packages. Install {}, or add its folder to "platforms" |
| E0911 | The startup file {} has no 'asm fn reset()' with no parameters: the compiler places it first, where the machine starts. Write asm fn reset() { ... jmp build.setup } |
| E0912 | 'build.{}' is a name the layout decides, which only a startup file and a per-bank file may use. Use it in the build's startup file, or name something of the program |
| E0913 | 'build.{}' is not a build name: they are {}. Use one of them |
| E0914 | A per-bank file is copied to the end of every bank, and 'build.{}' could point into the wrong bank: a per-bank file names only build.start. Use it, or move the code to the startup file |
| E0915 | A per-bank file is copied to the end of every bank, so it names only its own functions and labels, and '{}' is not the file's. Use build.start, or a function of this file |
| E0916 | 'build.move_areas' has no value: a {} build moves no areas into place. Remove the call |
| E0917 | The board '{}' points the interrupt vectors the program does not set to '{}', and the startup file has no function '{}'. Write asm fn {}() { rti } in the startup file |
| E0918 | The startup file '{}' does not exist ({}). Give the startup file's path relative to the project file's folder |
| E0919 | '{}' names a source file in the package's folder, and '{}' is not a .grousy file's name. Write the file's name alone, such as "startup.grousy" |
| E0920 | '{}.vectors' names the function a vector the program does not set points to. Add "default": "rti", a function of the startup file |
| E0922 | The build's {} file {} does not exist. Write the file, or correct the name that gives it |
| E0923 | platform.json has no 'file' and no 'boards', so a program has no file to be written to. Add "file", the program file's writer and extension, or boards that name theirs |
| E0924 | The board '{}' names no writer, and the platform has no 'file' of its own. Add "file": { "writer": ..., "extension": ... } to the board '{}' |
| E0925 | The board '{}' requires the {} vector (${}), and no data sets it. Write data {}_vector: u16 @ ${} = addr({}), with your function |
| E0926 | '{}.run' is one of two forms: a write to a range selects the bank written, under a mask, or an access to a range selects the bank its offset gives. Write { "write": "first..=last", "mask": "$0F" } or { "access": "first..=last" } |
| E0927 | '{}.run' selects banks, and the board has no 'banks' to show them in. Add "banks", or remove "run" |
| E0928 | Unknown bank model '{}' in '{}'. Use a data form, { "write": ..., "mask": ... } or { "access": ... }, or name the plug-in that provides the model in 'plugin' |
| E0929 | Bank {} of '{}' ({}) and bank {} of '{}' ({}) are the same part of the board's ROM: a bank starts at its number times its window's size. Use another bank for one of them |
| E0930 | Two bank windows of '{}.banks' overlap: {} and {}. Give each window its own addresses |
| E0931 | '{}.eachBank' gives bytes at the end of every bank, and the board has {} bank windows: which of their banks the CPU could start in is not known. Remove "eachBank", or use one window |
| E0932 | '{}' is not a vector of the CPU. Use {} |
| E0933 | '{}.banks' lists no bank window. Add { "area": "first..=last", "max": 16 }, or remove "banks" |
| E0934 | '{}.rom' lists no range: the compiler has nowhere to put the program. Add "first..=last", the ROM the program fills |
| E0935 | '{}' at {} is in the bank window {}, and its module is in the board's fixed ROM. Place it in {}, or put its module in a bank with 'import m @ area[n]' |
| E0936 | '{}' is not a .zip file, or it is damaged. Name a platform package: a folder or a .zip with platform.json |
| E0937 | Cannot install '{}': {}. Check the path, and that no other program has the package's files open |
| E0938 | {} is the main file of {} builds for the {} in {}: {}. Write the variant in a file that is the main file of one build, or of none |
| E0939 | Cannot uninstall '{}': {}. Check that no other program has the package's files open |
| E0940 | The build's {} '{}' sets '{}' to {}, which its type {} cannot hold. Declare it as '{}: {}' |
| E0941 | The variant '{}' has the base '{}', and the group '{}' has no variant '{}'. Use one of: {} |
| E0942 | The variant '{}' of the group '{}' has the base '{}', a variant of the group '{}'. Name a variant of the group '{}', or remove "base" |
| E0943 | The variant '{}' has itself as its base. Name another variant of the group, or remove "base" |
| E0944 | '{}' ships with Grousy, and verify checks installed packages. Name a package that grousy platform list shows as installed |
| E0945 | The variant '{}' has no title. Give it a "title" that says what it is, such as "8 KB expansion"; a base's is not taken |
| E0946 | The parameter '{}' of the module '{}' is {} ({}), and {} does not fit. Write a value that fits, or give the parameter another type in the module's header |
| E0947 | '.{}' places bytes, so it is not a label name. Use another name |
| E0948 | '{}' needs a value. Write one or more after it, separated by commas: {} 1, 2 |
| E0949 | A bytes line takes its values without '#'. Remove '#' |
| E0950 | A bytes line takes no strings. Declare the text as 'data', or write a character for each byte ('a', 'b') |
| E0951 | {} does not fit in a byte. Use a value from -128 to 255, .lo and .hi of it, or .word |
| E0952 | An address has two bytes, and .byte places one. Write name.lo or name.hi, or use .word |
| E0953 | {} does not fit in a word. Use a value from -32768 to 65535 |
| E0954 | .lo and .hi give one byte of an address, and .word places two. Remove it, or use .byte |
| E0955 | The processor would run into these bytes: {}. Move them after a jmp, rts or rti, or after the jsr whose routine reads them |
| E0956 | '{}' is a label of bytes, which are not instructions. Use a label with an instruction after it |
| E0957 | jmp ({}) at ${} reads its high byte from ${} on the 6502, since the address ends in $FF. Move the label, or use a 'var' for the vector |
| W0001 | '@{}' is not a doc comment tag. Use @param or @returns, or write the text without '@' |
| W0002 | '@{}' documents a function, and this comment is not a function's. Remove the tag, or write its text without '@' |
| W0003 | '{}' returns nothing, so '@returns' documents nothing. Remove it |
| W0004 | '@param' needs the name of a parameter. Write the name after '@param' |
| W0005 | '{}' has no parameter '{}'. Write the name of one of its parameters after '@param' |
| W0006 | '@param {}' is written twice in the comment of '{}'. Remove one |
| W0007 | '{}' is never used. Write '_' as the loop variable |
| W0008 | '{}' is never used. Remove it, or start its name with '_' to keep it |
| W0009 | '{}' is never used. Remove it, or start its name with '_' to keep it |
| W0010 | '{}' is imported but not used. Remove the import |
| W0011 | 'sed' does nothing on the {}, whose CPU has no decimal mode. Remove it, and use 'bcd' for decimal arithmetic |
| W0012 | This statement is never reached, since {}. Remove it |
