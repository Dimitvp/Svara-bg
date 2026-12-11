import { describe, expect, it } from 'vitest';
import { suggestEmailCorrection } from './email-typo.util';

describe('suggestEmailCorrection', () => {
  it.each([
    ['p.petrov00@gmaill.com',   'p.petrov00@gmail.com'],
    ['mgeorgieva@3gmail.con',   'mgeorgieva@gmail.com'],
    ['ivan@gmail.co',           'ivan@gmail.com'],
    ['ivan@gnail.com',          'ivan@gmail.com'],
    ['ivan@hotmial.com',        'ivan@hotmail.com'],
    ['ivan@abv.bgg',            'ivan@abv.bg'],
    ['ivan@avb.bg',             'ivan@abv.bg'],
    ['ivan@yahooo.com',         'ivan@yahoo.com'],
    ['ivan@company.con',        'ivan@company.com'],
    ['Ivan@GMAILL.COM',         'Ivan@gmail.com'],
  ])('suggests a correction for %s', (typed, expected) => {
    expect(suggestEmailCorrection(typed)).toBe(expected);
  });

  it.each([
    'ivan@gmail.com',
    'ivan@abv.bg',
    'ivan@email.com',
    'ivan@gmx.de',
    'maria@hardware-store.com',
    'ivan@company.bg',
    'ivan',
    'ivan@',
    '@gmail.com',
    'ivan@localhost',
  ])('leaves %s alone', email => {
    expect(suggestEmailCorrection(email)).toBeNull();
  });
});
