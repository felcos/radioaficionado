# ft8_lib (kgoba/ft8_lib)

- Proyecto: https://github.com/kgoba/ft8_lib
- Licencia: MIT (comprobada en el fichero `LICENSE` del repositorio el 2026-11-30)
- Uso en este repositorio: porte a C# (sin codigo nativo) de la logica de decodificacion FT8 en
  `src/RadioAficionado.Nativo.ModosDigitales/Ft8Gestionado/`: tablas LDPC(174,91), decodificador de
  propagacion de creencias, CRC-14, calculo del espectrograma, busqueda de candidatos por Costas,
  extraccion de LLR y desempaquetado de mensajes.

## Aviso de copyright y licencia

```
MIT License

Copyright (c) 2018 Kārlis Goba

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Nota

El protocolo FT8 y sus tablas (matriz LDPC, patron de Costas, mapa Gray) provienen de WSJT-X
(Joe Taylor K1JT et al.); ft8_lib los reimplementa y este porte parte de esa reimplementacion MIT.
No se ha copiado codigo de WSJT-X (GPL).
