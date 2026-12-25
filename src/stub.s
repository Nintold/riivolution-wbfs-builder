# start code that runs before the game's own entry point: copies the memory patches that no section of main.dol can hold.
# Table: address, length, length of the condition, condition bytes (filled up to 4), value bytes (filled up to 4). Address 0 = end.
	.globl _start
_start:
	lis 12, 0x1234          # table, filled in by the builder
	ori 12, 12, 0x5678
next:
	lwz 11, 0(12)
	lwz 10, 4(12)
	lwz 9, 8(12)
	addi 12, 12, 12
	cmplwi 11, 0
	beq done
	crclr 6                 # cr1.eq = condition failed
	cmplwi 9, 0
	beq value
	mtctr 9
	mr 8, 11
	mr 7, 12
1:	lbz 0, 0(8)
	lbz 6, 0(7)
	addi 8, 8, 1
	addi 7, 7, 1
	cmplw 0, 6
	beq 2f
	crset 6
2:	bdnz 1b
	addi 9, 9, 3
	rlwinm 9, 9, 0, 0, 29
	add 12, 12, 9
value:
	mr 7, 12                # source
	addi 0, 10, 3
	rlwinm 0, 0, 0, 0, 29
	add 12, 12, 0
	bc 12, 6, next
	mr 8, 11
	mr 9, 10
3:	cmplwi 9, 4
	blt 4f
	lwz 0, 0(7)
	stw 0, 0(8)
	addi 7, 7, 4
	addi 8, 8, 4
	addi 9, 9, -4
	b 3b
4:	cmplwi 9, 0
	beq 5f
	lbz 0, 0(7)
	stb 0, 0(8)
	addi 7, 7, 1
	addi 8, 8, 1
	addi 9, 9, -1
	b 4b
5:	rlwinm 9, 11, 0, 0, 26  # out of the data cache, into the instruction cache
6:	dcbst 0, 9
	sync
	icbi 0, 9
	addi 9, 9, 32
	cmplw 9, 8
	blt 6b
	sync
	isync
	b next
done:
	lis 12, 0x1234          # the game's entry point
	ori 12, 12, 0x5678
	mtctr 12
	bctr
