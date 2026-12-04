import { createAsyncThunk, createSlice } from '@reduxjs/toolkit';
import { authApi } from '../services/apiClient';

export const login = createAsyncThunk('auth/login', async ({ username, password }, { rejectWithValue }) => {
  try {
    const { data } = await authApi.login(username, password);
    localStorage.setItem('token', data.token);
    localStorage.setItem('role', data.role);
    localStorage.setItem('displayName', data.displayName || data.username || '');
    localStorage.setItem('username', data.username || '');
    localStorage.setItem('fullNameRu', data.fullNameRu || '');
    localStorage.setItem('fullNameKz', data.fullNameKz || '');
    localStorage.setItem('shortNameRu', data.shortNameRu || '');
    localStorage.setItem('shortNameKz', data.shortNameKz || '');
    return data;
  } catch (e) {
    return rejectWithValue(e.response?.data?.error || 'Ошибка входа');
  }
});

const slice = createSlice({
  name: 'auth',
  initialState: {
    token: localStorage.getItem('token'),
    role: localStorage.getItem('role') || 'viewer',
    displayName: localStorage.getItem('displayName') || '',
    username: localStorage.getItem('username') || '',
    fullNameRu: localStorage.getItem('fullNameRu') || '',
    fullNameKz: localStorage.getItem('fullNameKz') || '',
    shortNameRu: localStorage.getItem('shortNameRu') || '',
    shortNameKz: localStorage.getItem('shortNameKz') || '',
    status: 'idle',
    error: null
  },
  reducers: {
    logout(state) {
      state.token = null;
      state.role = 'viewer';
      state.displayName = '';
      state.username = '';
      state.fullNameRu = '';
      state.fullNameKz = '';
      state.shortNameRu = '';
      state.shortNameKz = '';
      localStorage.removeItem('token');
      localStorage.removeItem('role');
      localStorage.removeItem('displayName');
      localStorage.removeItem('username');
      localStorage.removeItem('fullNameRu');
      localStorage.removeItem('fullNameKz');
      localStorage.removeItem('shortNameRu');
      localStorage.removeItem('shortNameKz');
    }
  },
  extraReducers: (b) => {
    b.addCase(login.pending, (s) => { s.status = 'loading'; s.error = null; });
    b.addCase(login.fulfilled, (s, a) => {
      s.status = 'succeeded';
      s.token = a.payload.token;
      s.role = a.payload.role;
      s.displayName = a.payload.displayName || a.payload.username || '';
      s.username = a.payload.username || '';
      s.fullNameRu = a.payload.fullNameRu || '';
      s.fullNameKz = a.payload.fullNameKz || '';
      s.shortNameRu = a.payload.shortNameRu || '';
      s.shortNameKz = a.payload.shortNameKz || '';
    });
    b.addCase(login.rejected, (s, a) => { s.status = 'failed'; s.error = a.payload; });
  }
});

export const { logout } = slice.actions;
export default slice.reducer;
